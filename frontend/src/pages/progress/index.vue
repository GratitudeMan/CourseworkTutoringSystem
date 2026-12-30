<template>
  <view class="page">
    <view class="header">
      <text class="emoji" :class="{ bounce: statusText === 'processing' || statusText === 'queued' }">🔍</text>
      <text class="title">{{ statusText === 'queued' ? '作业排队中' : statusText === 'failed' ? '分析失败' : '正在分析作业' }}</text>
      <text class="desc">作业 #{{ homeworkId }} · 任务 #{{ taskId }}</text>
      <text class="tip">一般需要约 2～3 分钟。可随时离开，回来后会自动更新进度</text>
    </view>

    <view class="section">
      <view class="bar">
        <view class="fill" :style="{ width: progress + '%' }">
          <view v-if="statusText === 'processing' || statusText === 'queued'" class="fill-shine" />
        </view>
      </view>
      <text class="pct">{{ progress }}% · {{ stageLabel }}</text>

      <view class="card">
        <view
          v-for="(step, i) in steps"
          :key="i"
          class="list-item"
          :class="{ last: i === steps.length - 1, 'row-active': step.state === 'active' }"
        >
          <view class="icon" :class="step.state">
            <view v-if="step.state === 'active'" class="spinner" />
            <text v-else>{{ step.icon }}</text>
          </view>
          <view class="content">
            <text class="stitle">{{ step.title }}</text>
            <text class="smeta" :class="{ pulse: step.state === 'active' }">{{ step.meta }}</text>
          </view>
          <view v-if="step.state === 'active'" class="dots">
            <view class="dot d1" />
            <view class="dot d2" />
            <view class="dot d3" />
          </view>
        </view>
      </view>

      <text v-if="errorMessage" class="err">{{ errorMessage }}</text>

      <button v-if="statusText === 'processing' || statusText === 'queued'" class="btn-leave" @click="leaveForNow">
        先去做别的事
      </button>
      <view v-else-if="statusText === 'failed'" class="fail-actions">
        <button class="btn-retry" :loading="retrying" :disabled="retrying" @click="doRetry">重新分析</button>
        <button class="btn-leave" @click="goHome">返回首页</button>
      </view>

      <OfficialAccountGuide />
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad, onUnload } from '@dcloudio/uni-app'
import OfficialAccountGuide from '@/components/OfficialAccountGuide.vue'
import { getTaskStatus, retryHomework } from '@/api/homework'
import { goHomeTab } from '@/utils/nav'
import { clearPendingAnalysis, setPendingAnalysis } from '@/utils/pendingAnalysis'
import { formatSystemBusyToast, isSystemBusyError } from '@/utils/request'

const taskId = ref(0)
const homeworkId = ref(0)
const progress = ref(0)
const stage = ref('')
const statusText = ref('processing')
const errorMessage = ref('')
const retrying = ref(false)
let timer: ReturnType<typeof setInterval> | null = null

const stageLabel = computed(() => {
  const s = stage.value || ''
  const page = /^page:(\d+)\/(\d+)$/.exec(s)
  if (page) {
    const done = Number(page[1])
    const total = Number(page[2])
    if (done <= 0) return `准备分析（共 ${total} 页）`
    if (done >= total) return `已完成 ${total}/${total} 页`
    return `正在分析（已完成 ${done}/${total} 页）`
  }
  const map: Record<string, string> = {
    queued: '排队中',
    ocr: '切题识别',
    judging: '判题中',
    diagnosing: '错因分析',
    analyzing: '分析中',
    done: '已完成',
    failed: '失败',
  }
  if (statusText.value === 'queued') return '排队中'
  return map[s] || s || statusText.value
})

const steps = computed(() => {
  const p = progress.value
  const failed = statusText.value === 'failed'
  const queued = statusText.value === 'queued' || stage.value === 'queued'
  return [
    {
      title: '图片上传',
      meta: p >= 20 || !queued ? '已完成' : '进行中…',
      icon: p >= 20 || !queued ? '✓' : '○',
      state: p >= 20 || !queued ? 'done' : 'active',
    },
    {
      title: queued ? '排队等待' : '切题识别 (OCR)',
      meta: failed
        ? '失败'
        : queued
          ? '排队中…'
          : p >= 60
            ? '已完成'
            : p >= 20
              ? '进行中…'
              : '等待中',
      icon: failed ? '!' : queued ? '○' : p >= 60 ? '✓' : '○',
      state: failed ? 'fail' : queued ? 'active' : p >= 60 ? 'done' : p >= 20 ? 'active' : 'wait',
    },
    {
      title: '判题与错因分析',
      meta: failed ? '失败' : p >= 100 ? '已完成' : p >= 60 ? '进行中…' : '等待中',
      icon: failed ? '!' : p >= 100 ? '✓' : '○',
      state: failed ? 'fail' : p >= 100 ? 'done' : p >= 60 ? 'active' : 'wait',
    },
    {
      title: '生成结果',
      meta: p >= 100 && !failed ? '已完成' : p >= 90 && !failed ? '进行中…' : '等待中',
      icon: p >= 100 && !failed ? '✓' : '○',
      state: p >= 100 && !failed ? 'done' : p >= 90 && !failed ? 'active' : 'wait',
    },
  ]
})

onLoad((q) => {
  taskId.value = Number(q?.taskId || 0)
  homeworkId.value = Number(q?.homeworkId || 0)
  if (taskId.value && homeworkId.value) {
    setPendingAnalysis(taskId.value, homeworkId.value)
  }
  poll()
  // 排队阶段加快刷新；分析中仍 30s，避免打爆状态接口
  timer = setInterval(poll, statusText.value === 'queued' ? 5000 : 30000)
})

async function poll() {
  if (!taskId.value) return
  try {
    const t = await getTaskStatus(taskId.value)
    progress.value = t.progress
    stage.value = t.stage || ''
    statusText.value = t.status
    errorMessage.value = t.errorMessage || ''

    // 状态变化时调整轮询间隔
    if (timer && (t.status === 'queued' || t.status === 'processing')) {
      const want = t.status === 'queued' ? 5000 : 30000
      // 简单重启 interval：仅在 queued↔processing 切换时
      const mark = (timer as unknown as { __ms?: number }).__ms
      if (mark !== want) {
        clearInterval(timer)
        timer = setInterval(poll, want)
        ;(timer as unknown as { __ms?: number }).__ms = want
      }
    }

    if (t.status === 'done') {
      stop()
      clearPendingAnalysis(t.homeworkId)
      uni.redirectTo({ url: `/pages/result/index?id=${t.homeworkId}` })
    } else if (t.status === 'failed') {
      stop()
      clearPendingAnalysis(t.homeworkId)
      // 保留页面内失败原因，不再弹窗打断
    }
  } catch {
    /* keep */
  }
}

function stop() {
  if (timer) {
    clearInterval(timer)
    timer = null
  }
}

function goHome() {
  goHomeTab()
}

async function doRetry() {
  if (!homeworkId.value || retrying.value) return
  retrying.value = true
  try {
    const r = await retryHomework(homeworkId.value)
    taskId.value = r.taskId
    homeworkId.value = r.homeworkId
    progress.value = 0
    stage.value = 'queued'
    statusText.value = 'queued'
    errorMessage.value = ''
    setPendingAnalysis(r.taskId, r.homeworkId)
    stop()
    poll()
    timer = setInterval(poll, 5000)
    ;(timer as unknown as { __ms?: number }).__ms = 5000
  } catch (e: unknown) {
    if (isSystemBusyError(e)) {
      uni.showModal({
        title: '暂时无法重试',
        content: formatSystemBusyToast(e),
        showCancel: false,
      })
    } else {
      uni.showToast({
        title: String((e as { message?: string })?.message || '重试失败'),
        icon: 'none',
      })
    }
  } finally {
    retrying.value = false
  }
}

function leaveForNow() {
  if (taskId.value && homeworkId.value) {
    setPendingAnalysis(taskId.value, homeworkId.value)
  }
  uni.showToast({ title: '分析继续进行中', icon: 'none' })
  setTimeout(() => goHome(), 300)
}

onUnload(() => stop())
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
}
.header {
  text-align: center;
  padding: 80rpx 40rpx 24rpx;
}
.emoji {
  display: block;
  font-size: 88rpx;
  margin-bottom: 16rpx;
}
.emoji.bounce {
  animation: bounce 1.4s ease-in-out infinite;
}
.title {
  display: block;
  font-size: 44rpx;
  font-weight: 700;
  color: #1e293b;
}
.desc {
  display: block;
  margin-top: 12rpx;
  font-size: 26rpx;
  color: #64748b;
}
.tip {
  display: block;
  margin-top: 16rpx;
  font-size: 26rpx;
  color: #2563eb;
}
.section {
  padding: 24rpx 32rpx;
}
.bar {
  height: 16rpx;
  background: #e2e8f0;
  border-radius: 999rpx;
  overflow: hidden;
}
.fill {
  position: relative;
  height: 100%;
  background: #2563eb;
  transition: width 0.3s;
  overflow: hidden;
}
.fill-shine {
  position: absolute;
  top: 0;
  bottom: 0;
  width: 40%;
  background: linear-gradient(90deg, transparent, rgba(255, 255, 255, 0.45), transparent);
  animation: shine 1.2s linear infinite;
}
.pct {
  display: block;
  text-align: center;
  margin: 16rpx 0 32rpx;
  font-size: 28rpx;
  color: #64748b;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  padding: 8rpx 24rpx;
}
.list-item {
  display: flex;
  align-items: center;
  padding: 22rpx 0;
  border-bottom: 1px solid #e2e8f0;
}
.list-item.last {
  border-bottom: none;
}
.list-item.row-active {
  background: linear-gradient(90deg, rgba(37, 99, 235, 0.06), transparent);
  margin: 0 -24rpx;
  padding-left: 24rpx;
  padding-right: 24rpx;
  border-radius: 12rpx;
}
.icon {
  width: 64rpx;
  height: 64rpx;
  border-radius: 16rpx;
  margin-right: 20rpx;
  text-align: center;
  line-height: 64rpx;
  font-size: 28rpx;
  background: #f1f5f9;
  color: #94a3b8;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}
.icon.done {
  background: #dcfce7;
  color: #16a34a;
}
.icon.active {
  background: #dbeafe;
  color: #2563eb;
}
.icon.fail {
  background: #fee2e2;
  color: #dc2626;
}
.spinner {
  width: 28rpx;
  height: 28rpx;
  border: 4rpx solid #93c5fd;
  border-top-color: #2563eb;
  border-radius: 50%;
  animation: spin 0.8s linear infinite;
}
.content {
  flex: 1;
  min-width: 0;
}
.stitle {
  display: block;
  font-size: 30rpx;
  font-weight: 600;
  color: #1e293b;
}
.smeta {
  display: block;
  font-size: 24rpx;
  color: #64748b;
}
.smeta.pulse {
  color: #2563eb;
  animation: pulse-text 1.2s ease-in-out infinite;
}
.dots {
  display: flex;
  align-items: center;
  gap: 8rpx;
  margin-left: 12rpx;
}
.dot {
  width: 10rpx;
  height: 10rpx;
  border-radius: 50%;
  background: #2563eb;
  opacity: 0.3;
}
.dot.d1 {
  animation: blink 1.2s ease-in-out infinite;
}
.dot.d2 {
  animation: blink 1.2s ease-in-out 0.2s infinite;
}
.dot.d3 {
  animation: blink 1.2s ease-in-out 0.4s infinite;
}
.err {
  display: block;
  margin-top: 24rpx;
  color: #dc2626;
  font-size: 26rpx;
  text-align: center;
  white-space: pre-wrap;
}
.fail-actions {
  margin-top: 32rpx;
}
.btn-retry {
  background: #ea580c;
  color: #fff;
  border-radius: 16rpx;
  font-size: 30rpx;
  font-weight: 600;
}
.btn-retry::after {
  border: none;
}
.btn-leave {
  margin-top: 24rpx;
  background: #fff;
  color: #2563eb;
  border: 2rpx solid #2563eb;
  border-radius: 16rpx;
  font-size: 30rpx;
  font-weight: 600;
}
.btn-leave::after {
  border: none;
}

@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
@keyframes shine {
  from {
    transform: translateX(-150%);
  }
  to {
    transform: translateX(350%);
  }
}
@keyframes bounce {
  0%,
  100% {
    transform: translateY(0);
  }
  50% {
    transform: translateY(-10rpx);
  }
}
@keyframes pulse-text {
  0%,
  100% {
    opacity: 1;
  }
  50% {
    opacity: 0.45;
  }
}
@keyframes blink {
  0%,
  80%,
  100% {
    opacity: 0.25;
  }
  40% {
    opacity: 1;
  }
}
</style>
