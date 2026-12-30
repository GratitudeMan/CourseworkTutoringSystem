<template>
  <view class="page">
    <view class="brief">
      <MathText :text="session?.questionBrief || '加载中…'" />
    </view>
    <scroll-view class="msgs" scroll-y :scroll-into-view="scrollInto" scroll-with-animation>
      <view
        v-for="m in session?.messages || []"
        :id="'m' + m.id"
        :key="m.id"
        :class="['bubble', m.role === 'user' ? 'me' : 'ai']"
      >
        <view class="txt">
          <MathText :text="m.content" />
        </view>
      </view>
      <view v-if="sending" id="m-thinking" class="bubble ai thinking">
        <view class="think-row">
          <view class="spinner" />
          <text class="think-label">AI 老师思考中</text>
        </view>
        <view class="dots">
          <view class="dot d1" />
          <view class="dot d2" />
          <view class="dot d3" />
        </view>
      </view>
    </scroll-view>

    <view class="chips">
      <text class="chip" @click="quick('我还是不懂')">我还是不懂</text>
      <text class="chip" @click="quick('给我提示')">给我提示</text>
      <text class="chip" @click="quick('类似题怎么做')">类似题怎么做</text>
    </view>

    <view class="bar">
      <input
        v-model="text"
        class="input"
        confirm-type="send"
        placeholder="输入问题，或按住说话"
        :disabled="sending || closed"
        @confirm="sendText"
      />
      <button class="send" :disabled="sending || closed" @click="sendText">发送</button>
    </view>

    <view
      class="voice"
      :class="{ on: recording, disabled: sending || closed }"
      @touchstart.prevent="startVoice"
      @touchend.prevent="stopVoice"
      @mousedown.prevent="startVoice"
      @mouseup.prevent="stopVoice"
      @mouseleave="onVoiceCancel"
    >
      <text>{{ voiceHint }}</text>
    </view>
    <text class="rounds">还可再问 {{ session?.remainingRounds ?? '-' }} 轮 · 支持文字/语音</text>
    <text v-if="llmSource" class="llm-src">{{ llmSource }}</text>
  </view>
</template>

<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import {
  createChatSession,
  sendChatText,
  sendChatVoice,
  type ChatSession,
} from '@/api/chat'
import MathText from '@/components/MathText.vue'

const session = ref<ChatSession | null>(null)
const text = ref('')
const sending = ref(false)
const recording = ref(false)
const scrollInto = ref('')
const questionId = ref(0)
const llmSource = ref('')

const closed = computed(() => session.value?.status === 2)

function formatLlmSource(provider?: string | null, usedFallback?: boolean) {
  if (!provider?.trim()) return ''
  const label = provider.trim()
  return usedFallback ? `${label}（已回退）` : label
}
const voiceHint = computed(() => {
  if (closed.value) return '对话已结束'
  if (recording.value) return '松开结束…'
  return '按住 说话'
})

let mediaRecorder: MediaRecorder | null = null
let chunks: Blob[] = []
let recognition: any = null
let liveTranscript = ''
let recorder: UniApp.RecorderManager | null = null

function scrollBottom(toThinking = false) {
  nextTick(() => {
    if (toThinking || sending.value) {
      scrollInto.value = 'm-thinking'
      return
    }
    const list = session.value?.messages
    if (!list?.length) return
    scrollInto.value = 'm' + list[list.length - 1].id
  })
}

async function boot(opts: { questionId?: number; trainingItemId?: number }) {
  questionId.value = opts.questionId || 0
  try {
    session.value = await createChatSession(opts)
    scrollBottom()
    uni.setNavigationBarTitle({ title: opts.trainingItemId ? 'AI 老师 · 训练' : 'AI 老师' })
  } catch (e: any) {
    uni.showToast({ title: e?.message || '无法开启对话', icon: 'none' })
  }
}

async function sendText() {
  const content = text.value.trim()
  if (!content || !session.value || sending.value || closed.value) return
  await ask(content)
  text.value = ''
}

async function quick(msg: string) {
  if (!session.value || sending.value || closed.value) return
  await ask(msg)
}

async function ask(content: string, inputType = 'text') {
  if (!session.value) return
  sending.value = true
  // optimistic user bubble
  const tempId = Date.now()
  session.value.messages.push({
    id: tempId,
    role: 'user',
    content: inputType === 'voice' ? `[语音] ${content}` : content,
    inputType,
    createdAt: new Date().toISOString(),
  })
  scrollBottom(true)
  try {
    const r = await sendChatText(session.value.id, content, inputType)
    session.value.roundCount = r.roundCount
    session.value.remainingRounds = r.remainingRounds
    if (r.remainingRounds <= 0) session.value.status = 2
    session.value.messages.push({
      id: r.messageId,
      role: 'assistant',
      content: r.content,
      createdAt: new Date().toISOString(),
    })
    llmSource.value = formatLlmSource(r.llmProvider, r.usedFallback)
    scrollBottom()
  } catch (e: any) {
    session.value.messages = session.value.messages.filter((m) => m.id !== tempId)
    uni.showToast({ title: e?.message || '发送失败', icon: 'none' })
  } finally {
    sending.value = false
  }
}

function startBrowserRecognition() {
  liveTranscript = ''
  const SR = (window as any).SpeechRecognition || (window as any).webkitSpeechRecognition
  if (!SR) return
  recognition = new SR()
  recognition.lang = 'zh-CN'
  recognition.interimResults = true
  recognition.continuous = true
  recognition.onresult = (ev: any) => {
    let t = ''
    for (let i = 0; i < ev.results.length; i++) t += ev.results[i][0].transcript
    liveTranscript = t.trim()
  }
  try {
    recognition.start()
  } catch {
    /* ignore */
  }
}

function stopBrowserRecognition() {
  try {
    recognition?.stop()
  } catch {
    /* ignore */
  }
  recognition = null
}

async function startVoice() {
  if (sending.value || closed.value || !session.value || recording.value) return
  recording.value = true
  liveTranscript = ''

  // #ifdef H5
  startBrowserRecognition()
  if (typeof MediaRecorder !== 'undefined') {
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
      chunks = []
      mediaRecorder = new MediaRecorder(stream)
      mediaRecorder.ondataavailable = (e) => {
        if (e.data.size) chunks.push(e.data)
      }
      mediaRecorder.start()
    } catch {
      uni.showToast({ title: '无法访问麦克风', icon: 'none' })
      recording.value = false
      stopBrowserRecognition()
    }
  }
  // #endif

  // #ifndef H5
  recorder = uni.getRecorderManager()
  recorder.onStop(async (res) => {
    await uploadVoice(res.tempFilePath, liveTranscript)
  })
  recorder.start({ format: 'mp3', duration: 60000 })
  // #endif
}

function onVoiceCancel() {
  if (!recording.value) return
  // treat as stop
  stopVoice()
}

async function stopVoice() {
  if (!recording.value) return
  recording.value = false

  // #ifdef H5
  stopBrowserRecognition()
  const transcript = liveTranscript
  if (mediaRecorder && mediaRecorder.state !== 'inactive') {
    await new Promise<void>((resolve) => {
      mediaRecorder!.onstop = () => resolve()
      mediaRecorder!.stop()
      mediaRecorder!.stream.getTracks().forEach((t) => t.stop())
    })
    const blob = new Blob(chunks, { type: 'audio/webm' })
    if (transcript) {
      // Prefer transcript-as-text when ASR mock; still try upload with transcript
      const filePath = await blobToTempPath(blob)
      if (filePath) {
        await uploadVoice(filePath, transcript)
        return
      }
      await ask(transcript, 'voice')
      return
    }
    if (blob.size > 0) {
      const filePath = await blobToTempPath(blob)
      if (filePath) await uploadVoice(filePath, transcript)
      else uni.showToast({ title: '未识别到语音，请改用文字', icon: 'none' })
    } else if (transcript) {
      await ask(transcript, 'voice')
    } else {
      uni.showToast({ title: '未识别到语音，请再说一次或打字', icon: 'none' })
    }
  } else if (transcript) {
    await ask(transcript, 'voice')
  } else {
    uni.showToast({ title: '未识别到语音', icon: 'none' })
  }
  // #endif

  // #ifndef H5
  recorder?.stop()
  // #endif
}

function blobToTempPath(blob: Blob): Promise<string | null> {
  return new Promise((resolve) => {
    // H5: uni.uploadFile accepts blob URL in some runtimes; write via FileReader + fake path
    const url = URL.createObjectURL(blob)
    // @ts-expect-error uni H5 may accept blob url
    resolve(url)
  })
}

async function uploadVoice(filePath: string, transcript?: string) {
  if (!session.value) return
  sending.value = true
  scrollBottom(true)
  try {
    const r = await sendChatVoice(session.value.id, filePath, transcript || undefined)
    if (r.userContent) {
      session.value.messages.push({
        id: Date.now(),
        role: 'user',
        content: r.userContent,
        inputType: 'voice',
        createdAt: new Date().toISOString(),
      })
    }
    session.value.roundCount = r.roundCount
    session.value.remainingRounds = r.remainingRounds
    if (r.remainingRounds <= 0) session.value.status = 2
    session.value.messages.push({
      id: r.messageId,
      role: 'assistant',
      content: r.content,
      createdAt: new Date().toISOString(),
    })
    llmSource.value = formatLlmSource(r.llmProvider, r.usedFallback)
    scrollBottom()
  } catch (e: any) {
    if (transcript) {
      await ask(transcript, 'voice')
    } else {
      uni.showToast({ title: e?.message || '语音发送失败，请改用文字', icon: 'none' })
    }
  } finally {
    sending.value = false
  }
}

onLoad((q) => {
  const questionIdParam = Number(q?.questionId || 0)
  const trainingItemId = Number(q?.trainingItemId || 0)
  if (trainingItemId) boot({ trainingItemId })
  else if (questionIdParam) boot({ questionId: questionIdParam })
  else uni.showToast({ title: '缺少题目参数', icon: 'none' })
})
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  display: flex;
  flex-direction: column;
  padding-bottom: 24rpx;
}
.brief {
  margin: 16rpx 24rpx;
  padding: 16rpx 20rpx;
  background: #f1f5f9;
  border-radius: 12rpx;
  font-size: 24rpx;
  color: #64748b;
}
.msgs {
  flex: 1;
  height: 0;
  min-height: 520rpx;
  padding: 0 24rpx;
  box-sizing: border-box;
}
.bubble {
  max-width: 85%;
  margin-bottom: 16rpx;
  padding: 20rpx 24rpx;
  border-radius: 20rpx;
  font-size: 28rpx;
  line-height: 1.55;
}
.bubble.ai {
  background: #fff;
  color: #1e293b;
  border: 1px solid #e2e8f0;
  align-self: flex-start;
  margin-right: auto;
}
.bubble.me {
  background: #2563eb;
  color: #fff;
  margin-left: auto;
}
.bubble.thinking {
  min-width: 280rpx;
  border-color: #bfdbfe;
  background: linear-gradient(135deg, #eff6ff 0%, #ffffff 70%);
  animation: think-pulse 1.6s ease-in-out infinite;
}
.think-row {
  display: flex;
  align-items: center;
  gap: 14rpx;
  margin-bottom: 12rpx;
}
.spinner {
  width: 28rpx;
  height: 28rpx;
  border-radius: 50%;
  border: 4rpx solid #bfdbfe;
  border-top-color: #2563eb;
  animation: spin 0.75s linear infinite;
}
.think-label {
  font-size: 26rpx;
  color: #2563eb;
  font-weight: 600;
}
.dots {
  display: flex;
  gap: 10rpx;
  padding-left: 4rpx;
}
.dot {
  width: 12rpx;
  height: 12rpx;
  border-radius: 50%;
  background: #2563eb;
  opacity: 0.35;
  animation: bounce 1.2s ease-in-out infinite;
}
.dot.d2 {
  animation-delay: 0.18s;
}
.dot.d3 {
  animation-delay: 0.36s;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
@keyframes bounce {
  0%,
  80%,
  100% {
    transform: translateY(0);
    opacity: 0.3;
  }
  40% {
    transform: translateY(-8rpx);
    opacity: 1;
  }
}
@keyframes think-pulse {
  0%,
  100% {
    box-shadow: 0 0 0 0 rgba(37, 99, 235, 0.12);
  }
  50% {
    box-shadow: 0 0 0 8rpx rgba(37, 99, 235, 0.06);
  }
}
.txt {
  word-break: break-word;
}
/* #ifdef H5 */
.bubble.me :deep(.math),
.bubble.me :deep(.katex) {
  color: #fff !important;
}
.bubble.ai :deep(.math) {
  color: #1e293b;
}
/* #endif */
.chips {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
  padding: 8rpx 24rpx 12rpx;
}
.chip {
  font-size: 24rpx;
  padding: 10rpx 18rpx;
  background: #fff;
  border: 1px solid #e2e8f0;
  border-radius: 999rpx;
  color: #475569;
}
.bar {
  display: flex;
  gap: 12rpx;
  padding: 8rpx 24rpx;
  align-items: center;
}
.input {
  flex: 1;
  background: #fff;
  border-radius: 16rpx;
  padding: 16rpx 20rpx;
  font-size: 28rpx;
  border: 1px solid #e2e8f0;
}
.send {
  background: #2563eb;
  color: #fff;
  font-size: 28rpx;
  font-weight: 600;
  border-radius: 16rpx;
  padding: 0 28rpx;
  line-height: 2.2;
}
.voice {
  margin: 8rpx 24rpx 0;
  text-align: center;
  padding: 22rpx;
  background: #eff6ff;
  color: #2563eb;
  font-weight: 700;
  font-size: 30rpx;
  border-radius: 20rpx;
  border: 2rpx solid #bfdbfe;
  user-select: none;
}
.voice.on {
  background: #2563eb;
  color: #fff;
}
.voice.disabled {
  opacity: 0.45;
}
.rounds {
  display: block;
  text-align: center;
  margin-top: 10rpx;
  font-size: 22rpx;
  color: #94a3b8;
}
.llm-src {
  display: block;
  text-align: center;
  margin-top: 6rpx;
  font-size: 20rpx;
  color: #64748b;
}
</style>
