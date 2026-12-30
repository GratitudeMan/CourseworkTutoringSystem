<template>
  <view class="page" v-if="q">
    <view class="tags">
      <text :class="['tag', statusClass]">{{ statusText }}</text>
      <text v-if="showErrorTag" class="tag kp">{{ q.diagnosis!.errorTypeName }}</text>
      <text class="tag mute">{{ typeName(q.questionType) }}</text>
    </view>

    <view v-if="rawCropPath || diagramFailed" class="diagram-card">
      <text class="label">原题截图</text>
      <CachedImage
        v-if="rawCropPath"
        img-class="diagram"
        miss-class="diagram-miss"
        :src="rawCropPath"
        mode="widthFix"
        show-menu-by-longpress
        show-miss
        miss-text="图片加载失败"
        preview
        @error="onDiagramError"
        @load="diagramFailed = false"
      />
      <text v-if="rawCropPath && !diagramFailed" class="diagram-hint">点击可放大查看</text>
    </view>

    <view class="preview">
      <text class="label">题目</text>
      <MathText :text="displayStem" />
    </view>

    <view class="card">
      <text class="label">你的作答</text>
      <view :class="['ans', studentTone]">
        <MathText :text="studentDisplay" />
      </view>
      <text v-if="!q.studentAnswer" class="warn">未提供学生答案，无法自动判对错</text>
    </view>

    <view class="card">
      <text class="label">正确答案</text>
      <view class="ans ok">
        <MathText :text="q.standardAnswer || '—'" />
      </view>
    </view>

    <view v-if="showErrorAnalysis" class="card danger-border">
      <text class="label strong">错因分析</text>
      <view class="diag-row">
        <text class="tag wrong">{{ q.diagnosis!.errorTypeName }}</text>
        <view class="diag">
          <MathText :text="q.diagnosis!.summary" />
        </view>
      </view>
    </view>

    <view v-if="sol" class="card">
      <text class="label strong">解题步骤</text>
      <view v-if="sol.setup" class="block">
        <text class="step-title">设：</text>
        <MathText :text="sol.setup" />
      </view>
      <view v-for="s in sol.steps" :key="s.stepNo" class="block">
        <text class="step-title">{{ s.stepNo }}. {{ s.title }}</text>
        <MathText v-if="s.content" :text="s.content" />
        <MathText v-if="s.formula" :text="s.formula" block />
      </view>
      <view v-if="sol.finalFormula" class="block">
        <text class="step-title">结论</text>
        <MathText :text="sol.finalFormula" block />
      </view>
      <view v-if="sol.explanation" class="block explain">
        <text class="step-title">讲解</text>
        <MathText :text="sol.explanation" />
      </view>
    </view>

    <view v-if="q.questionType === 5 && !q.manualConfirmed" class="actions">
      <button class="btn outline" @click="confirm(true)">我判对了</button>
      <button class="btn primary" @click="confirm(false)">我判错了</button>
    </view>

    <view class="actions">
      <button class="btn primary" @click="goChat">问 AI 老师</button>
      <button class="btn outline" @click="showTypePicker = true">练类似题</button>
    </view>
  </view>
  <view v-else class="page loading"><text>加载中…</text></view>

  <TrainTypePicker
    v-model="showTypePicker"
    :initial-types="defaultTrainTypes"
    @confirm="startTrain"
  />
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import MathText from '@/components/MathText.vue'
import TrainTypePicker from '@/components/TrainTypePicker.vue'
import CachedImage from '@/components/CachedImage.vue'
import { getHomeworkDetail, type QuestionResult } from '@/api/homework'
import { removeCachedImage } from '@/utils/imageCache'
import { request } from '@/utils/request'

const q = ref<QuestionResult | null>(null)
const questionId = ref(0)
const homeworkId = ref(0)
const showTypePicker = ref(false)
const cropOverride = ref('')
const diagramFailed = ref(false)

const sol = computed(() => q.value?.solution || q.value?.diagnosis?.solution || null)

/** 答对题不应展示错因标签；0/解法讲解 只挂了解题步骤 */
const showErrorTag = computed(() => {
  const d = q.value?.diagnosis
  if (!d || q.value?.isCorrect) return false
  const name = (d.errorTypeName || '').trim()
  if (!name || name === '解法讲解' || name === '其他') return false
  if (d.errorType === 0) return false
  return true
})

const showErrorAnalysis = computed(() => showErrorTag.value)

const rawCropPath = computed(() => {
  const fromApi = q.value?.cropImageUrl || (q.value as QuestionResult & { CropImageUrl?: string })?.CropImageUrl
  return (fromApi || cropOverride.value || '').trim()
})

/** 题干里的【图形】长描述有图时可折叠，避免重复占屏 */
const displayStem = computed(() => {
  const stem = q.value?.stem || ''
  if (!rawCropPath.value) return stem
  const idx = stem.indexOf('\n【图形】')
  if (idx >= 0) return stem.slice(0, idx).trim()
  return stem
})

function onDiagramError() {
  diagramFailed.value = true
  removeCachedImage(rawCropPath.value)
  try {
    if (questionId.value) uni.removeStorageSync(`q_crop_${questionId.value}`)
  } catch {
    /* ignore */
  }
}

const isPending = computed(() => {
  if (!q.value) return false
  if (q.value.questionType === 5 && !q.value.manualConfirmed) return true
  return q.value.isCorrect === null || q.value.isCorrect === undefined
})

const statusText = computed(() => {
  if (!q.value) return ''
  if (isPending.value) return '待确认'
  return q.value.isCorrect ? '正确' : '错误'
})

const statusClass = computed(() => {
  if (isPending.value) return 'pending'
  return q.value?.isCorrect ? 'right' : 'wrong'
})

const studentDisplay = computed(() => q.value?.studentAnswer || '（未作答）')

const studentTone = computed(() => {
  if (!q.value?.studentAnswer) return 'mute'
  if (isPending.value) return 'mute'
  const ans = q.value.studentAnswer
  if (ans.includes('作答未识别成功') || ans.includes('未识别')) return 'warn'
  return q.value.isCorrect ? 'ok' : 'bad'
})

function typeName(t: number) {
  return ({ 1: '选择题', 2: '填空题', 3: '计算题', 4: '应用题', 5: '证明/开放' } as Record<number, string>)[t] || '题目'
}

async function load(id: number) {
  questionId.value = id
  diagramFailed.value = false
  try {
    try {
      const cached = String(uni.getStorageSync(`q_crop_${id}`) || '')
      // 真机上丢弃指向本机回环的旧缓存
      cropOverride.value =
        /https?:\/\/(127\.0\.0\.1|localhost)\b/i.test(cached) ? '' : cached
      if (!cropOverride.value && cached) {
        try {
          uni.removeStorageSync(`q_crop_${id}`)
        } catch {
          /* ignore */
        }
      }
    } catch {
      cropOverride.value = ''
    }

    q.value = await request<QuestionResult>({ url: `/questions/${id}` })

    if (!q.value.cropImageUrl && homeworkId.value) {
      try {
        const detail = await getHomeworkDetail(homeworkId.value)
        const matched = detail.questions.find((x) => x.id === id)
        if (matched?.cropImageUrl) {
          q.value = { ...q.value, cropImageUrl: matched.cropImageUrl }
          cropOverride.value = matched.cropImageUrl
        }
      } catch {
        // ignore fallback errors
      }
    }

    uni.setNavigationBarTitle({ title: q.value ? `第 ${q.value.questionNo} 题` : '题目详情' })
  } catch (e: any) {
    uni.showToast({ title: e?.message || '加载失败', icon: 'none' })
  }
}

async function confirm(isCorrect: boolean) {
  try {
    await request({
      url: `/questions/${questionId.value}/confirm`,
      method: 'PUT',
      data: { isCorrect },
    })
    uni.showToast({ title: '已确认', icon: 'success' })
    load(questionId.value)
  } catch (e: any) {
    uni.showToast({ title: e?.message || '失败', icon: 'none' })
  }
}

function goChat() {
  if (!questionId.value) return
  uni.navigateTo({ url: `/pages/chat/index?questionId=${questionId.value}` })
}


const defaultTrainTypes = computed(() => {
  const t = q.value?.questionType
  if (!t) return [1, 2, 3, 4]
  const mapped = t === 5 ? 4 : t
  return mapped >= 1 && mapped <= 4 ? [mapped] : [1, 2, 3, 4]
})

function startTrain(types: number[]) {
  if (!homeworkId.value) {
    uni.showToast({ title: '请从作业结果进入训练', icon: 'none' })
    return
  }
  uni.navigateTo({
    url: `/pages/training/index?homeworkId=${homeworkId.value}&types=${types.join(',')}&forceNew=1`,
  })
}

onLoad((opt) => {
  const id = Number(opt?.id || 0)
  homeworkId.value = Number(opt?.homeworkId || 0)
  if (id) load(id)
})
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding: 24rpx 32rpx 80rpx;
  color: #1e293b;
}
.loading {
  text-align: center;
  padding: 80rpx;
  color: #64748b;
}
.tags {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
  margin-bottom: 24rpx;
}
.tag {
  font-size: 22rpx;
  padding: 6rpx 16rpx;
  border-radius: 8rpx;
}
.tag.right {
  background: #dcfce7;
  color: #16a34a;
}
.tag.wrong {
  background: #fee2e2;
  color: #dc2626;
}
.tag.pending {
  background: #fef3c7;
  color: #d97706;
}
.tag.kp {
  background: #dbeafe;
  color: #2563eb;
}
.tag.mute {
  background: #f1f5f9;
  color: #64748b;
}
.diagram-card {
  background: #fff;
  border-radius: 24rpx;
  padding: 24rpx;
  margin-bottom: 20rpx;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
:deep(.diagram) {
  display: block;
  width: 100%;
  margin-top: 12rpx;
  border-radius: 12rpx;
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
}
.diagram-hint {
  display: block;
  margin-top: 12rpx;
  font-size: 22rpx;
  color: #94a3b8;
}
:deep(.diagram-miss) {
  margin-top: 12rpx;
  padding: 36rpx 24rpx;
  background: #f8fafc;
  border: 2rpx dashed #e2e8f0;
  border-radius: 12rpx;
}
.diagram-miss-text {
  display: block;
  font-size: 28rpx;
  font-weight: 600;
  color: #64748b;
}
.diagram-miss-sub {
  display: block;
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #94a3b8;
  line-height: 1.45;
}
.diagram-miss-url {
  display: block;
  margin-top: 12rpx;
  font-size: 20rpx;
  color: #cbd5e1;
  word-break: break-all;
}
.preview {
  background: #f1f5f9;
  border-radius: 16rpx;
  padding: 24rpx;
  margin-bottom: 20rpx;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  padding: 28rpx;
  margin-bottom: 20rpx;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
.danger-border {
  border-left: 6rpx solid #dc2626;
}
.label {
  display: block;
  font-size: 24rpx;
  color: #64748b;
  margin-bottom: 12rpx;
}
.label.strong {
  font-weight: 600;
  color: #1e293b;
  font-size: 28rpx;
}
.ans {
  font-size: 32rpx;
  font-weight: 600;
}
.ans.ok {
  color: #16a34a;
}
.ans.bad {
  color: #dc2626;
}
.ans.mute {
  color: #94a3b8;
  font-weight: 500;
}
.warn {
  display: block;
  margin-top: 12rpx;
  font-size: 24rpx;
  color: #d97706;
}
.diag-row {
  display: flex;
  flex-direction: column;
  gap: 12rpx;
}
.diag {
  font-size: 28rpx;
  color: #1e293b;
  line-height: 1.6;
}
.block {
  margin-top: 24rpx;
}
.step-title {
  display: block;
  font-weight: 700;
  font-size: 28rpx;
  color: #1e293b;
  margin-bottom: 8rpx;
}
.explain {
  padding-top: 8rpx;
  border-top: 1px solid #e2e8f0;
}
.actions {
  display: flex;
  gap: 16rpx;
  margin-top: 8rpx;
  margin-bottom: 16rpx;
}
.btn {
  flex: 1;
  border-radius: 24rpx;
  font-size: 28rpx;
  font-weight: 600;
  line-height: 2.4;
}
.btn.primary {
  background: #2563eb;
  color: #fff;
}
.btn.outline {
  background: #fff;
  color: #2563eb;
  border: 2rpx solid #2563eb;
}
</style>
