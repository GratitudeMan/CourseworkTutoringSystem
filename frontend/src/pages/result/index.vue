<template>
  <view class="page" v-if="detail">
    <view class="header">
      <text class="title">{{ detail.title || (isFailed ? '分析失败' : '作业结果') }}</text>
      <text class="desc">
        {{ formatTime(detail.submittedAt) }}
        <text v-if="!isFailed"> · 共 {{ detail.totalQuestions }} 题</text>
        <text v-else> · {{ detail.subject }}</text>
      </text>
    </view>

    <view v-if="isFailed" class="section">
      <view class="fail-card">
        <text class="fail-title">未能完成分析</text>
        <text class="fail-msg">{{ detail.errorMessage || '分析失败，请重新提交。若多次失败，可检查网络或稍后再试。' }}</text>
        <button class="retry-btn" :loading="retrying" :disabled="retrying" @click="doRetry">重新分析</button>
      </view>
      <OfficialAccountGuide />
    </view>

    <view v-else class="section">
      <view class="stat-row">
        <view class="stat-box">
          <text class="num ok">{{ detail.correctCount }}</text>
          <text class="label">正确</text>
        </view>
        <view class="stat-box">
          <text class="num bad">{{ detail.wrongCount }}</text>
          <text class="label">错误</text>
        </view>
        <view class="stat-box">
          <text class="num pending">{{ pendingCount }}</text>
          <text class="label">待确认</text>
        </view>
      </view>

      <view class="weak">
        <text v-if="weakHint" class="weak-text">薄弱点：<text class="strong">{{ weakHint }}</text></text>
        <text v-else class="weak-text">将按错因生成换数字的变式巩固题</text>
        <button class="train-btn" @click="showTypePicker = true">开始靶向训练</button>
      </view>

      <text class="section-title">题目列表</text>
      <view class="card">
        <view
          v-for="(q, idx) in detail.questions"
          :key="q.id"
          class="list-item"
          :class="{ last: idx === detail.questions.length - 1 }"
          @click="openQuestion(q)"
        >
          <view class="content">
            <text class="q-title">第 {{ q.questionNo }} 题 · {{ typeName(q.questionType) }}</text>
            <CachedImage
              v-if="q.cropImageUrl"
              img-class="q-thumb"
              :src="q.cropImageUrl"
              mode="aspectFill"
              lazy-load
            />
            <text class="q-meta">{{ preview(q.stem) }}</text>
          </view>
          <text :class="['tag', tagClass(q)]">{{ tagText(q) }}</text>
        </view>
      </view>

      <OfficialAccountGuide />
    </view>
  </view>
  <view v-else class="page loading"><text>加载中…</text></view>

  <TrainTypePicker v-model="showTypePicker" :initial-types="suggestTypes" @confirm="startTrain" />
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import TrainTypePicker from '@/components/TrainTypePicker.vue'
import CachedImage from '@/components/CachedImage.vue'
import OfficialAccountGuide from '@/components/OfficialAccountGuide.vue'
import {
  getHomeworkDetail,
  retryHomework,
  type HomeworkDetail,
  type QuestionResult,
} from '@/api/homework'
import { previewStem } from '@/utils/mathDisplay'
import { setPendingAnalysis } from '@/utils/pendingAnalysis'
import { formatSystemBusyToast, isSystemBusyError } from '@/utils/request'

const detail = ref<HomeworkDetail | null>(null)
const showTypePicker = ref(false)
const retrying = ref(false)

const isFailed = computed(() => detail.value?.status === 'failed')

const pendingCount = computed(() => {
  if (!detail.value) return 0
  return detail.value.questions.filter((q) => isPending(q)).length
})

const weakHint = computed(() => {
  const errs = detail.value?.questions
    .map((q) => q.diagnosis?.errorTypeName)
    .filter(Boolean) as string[]
  if (!errs?.length) return ''
  return [...new Set(errs)].slice(0, 2).join('、')
})

function isPending(q: QuestionResult) {
  if (q.questionType === 5 && !q.manualConfirmed) return true
  return q.isCorrect === null || q.isCorrect === undefined
}

function typeName(t: number) {
  return ({ 1: '选择', 2: '填空', 3: '计算', 4: '应用', 5: '证明' } as Record<number, string>)[t] || '题目'
}

function preview(stem: string) {
  return previewStem(stem, 40)
}

function tagText(q: QuestionResult) {
  if (isPending(q)) return '待确认'
  return q.isCorrect ? '正确' : '错误'
}

function tagClass(q: QuestionResult) {
  if (isPending(q)) return 'pending'
  return q.isCorrect ? 'right' : 'wrong'
}

function formatTime(iso?: string | null) {
  if (!iso) return ''
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return iso
  const m = d.getMonth() + 1
  const day = d.getDate()
  const hh = String(d.getHours()).padStart(2, '0')
  const mm = String(d.getMinutes()).padStart(2, '0')
  return `${m}月${day}日 ${hh}:${mm}`
}

async function doRetry() {
  if (!detail.value?.id || retrying.value) return
  retrying.value = true
  try {
    const r = await retryHomework(detail.value.id)
    setPendingAnalysis(r.taskId, r.homeworkId)
    uni.redirectTo({
      url: `/pages/progress/index?taskId=${r.taskId}&homeworkId=${r.homeworkId}`,
    })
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

function openQuestion(q: QuestionResult) {
  if (q.cropImageUrl) {
    try {
      uni.setStorageSync(`q_crop_${q.id}`, q.cropImageUrl)
    } catch {
      // ignore
    }
  }
  uni.navigateTo({
    url: `/pages/question/detail?id=${q.id}&homeworkId=${detail.value?.id || ''}`,
  })
}

/** 预勾选：错题题型（证明→应用）；无错题则全部 */
const suggestTypes = computed(() => {
  const qs = detail.value?.questions || []
  const wrongs = qs.filter((q) => q.isCorrect === false)
  const source = wrongs.length ? wrongs : qs
  const set = new Set<number>()
  for (const q of source) {
    const t = q.questionType === 5 ? 4 : q.questionType
    if (t >= 1 && t <= 4) set.add(t)
  }
  return set.size ? [...set] : [1, 2, 3, 4]
})

function startTrain(_types: number[]) {
  if (!detail.value?.id) return
  uni.navigateTo({
    url: `/pages/training/index?homeworkId=${detail.value.id}&fromWrongs=1&forceNew=1`,
  })
}

onLoad((q) => {
  const id = Number(q?.id || 0)
  if (!id) return
  getHomeworkDetail(id)
    .then((d) => {
      detail.value = d
    })
    .catch((e: any) => uni.showToast({ title: e?.message || '加载失败', icon: 'none' }))
})
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding-bottom: 48rpx;
}
.loading {
  padding: 80rpx;
  color: #64748b;
  text-align: center;
}
.header {
  padding: 32rpx 40rpx 24rpx;
}
.title {
  display: block;
  font-size: 40rpx;
  font-weight: 700;
  color: #1e293b;
}
.desc {
  display: block;
  margin-top: 8rpx;
  font-size: 26rpx;
  color: #64748b;
}
.section {
  padding: 0 32rpx;
}
.fail-card {
  background: #fff;
  border-radius: 24rpx;
  padding: 40rpx 32rpx;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
.fail-title {
  display: block;
  font-size: 34rpx;
  font-weight: 700;
  color: #b91c1c;
}
.fail-msg {
  display: block;
  margin-top: 16rpx;
  font-size: 28rpx;
  line-height: 1.6;
  color: #475569;
  white-space: pre-wrap;
}
.retry-btn {
  margin-top: 32rpx;
  background: #ea580c;
  color: #fff;
  font-size: 30rpx;
  font-weight: 600;
  border-radius: 16rpx;
}
.stat-row {
  display: flex;
  gap: 16rpx;
}
.stat-box {
  flex: 1;
  background: #fff;
  border-radius: 24rpx;
  padding: 28rpx 0;
  text-align: center;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
.num {
  display: block;
  font-size: 48rpx;
  font-weight: 700;
}
.num.ok {
  color: #16a34a;
}
.num.bad {
  color: #dc2626;
}
.num.pending {
  color: #f59e0b;
}
.label {
  display: block;
  margin-top: 4rpx;
  font-size: 24rpx;
  color: #64748b;
}
.weak {
  margin-top: 24rpx;
  padding: 24rpx;
  background: #dbeafe;
  border-radius: 24rpx;
}
.weak-text {
  font-size: 28rpx;
  color: #2563eb;
}
.strong {
  font-weight: 700;
}
.train-btn {
  margin-top: 20rpx;
  background: #2563eb;
  color: #fff;
  font-size: 28rpx;
  font-weight: 600;
  border-radius: 20rpx;
  line-height: 2.4;
}
.section-title {
  display: block;
  margin: 36rpx 0 16rpx 8rpx;
  font-size: 28rpx;
  font-weight: 600;
  color: #64748b;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  overflow: hidden;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
.list-item {
  display: flex;
  align-items: center;
  padding: 28rpx;
  border-bottom: 1px solid #e2e8f0;
}
.list-item.last {
  border-bottom: none;
}
.content {
  flex: 1;
  min-width: 0;
  padding-right: 16rpx;
}
.q-title {
  display: block;
  font-size: 30rpx;
  font-weight: 600;
  color: #1e293b;
}
:deep(.q-thumb) {
  display: block;
  width: 200rpx;
  height: 120rpx;
  margin-top: 12rpx;
  border-radius: 10rpx;
  background: #e2e8f0;
}
.q-meta {
  display: block;
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #64748b;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.tag {
  flex-shrink: 0;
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
</style>
