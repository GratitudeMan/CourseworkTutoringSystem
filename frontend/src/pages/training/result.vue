<template>
  <view class="page" v-if="plan">
    <view class="header">
      <text class="title">{{ plan.title || '训练结果' }}</text>
      <text class="desc">{{ timeText }} · 共 {{ plan.questionCount }} 题</text>
    </view>

    <view class="section">
      <view class="stat-row">
        <view class="stat-box">
          <text class="num ok">{{ correctCount }}</text>
          <text class="label">正确</text>
        </view>
        <view class="stat-box">
          <text class="num bad">{{ wrongCount }}</text>
          <text class="label">错误</text>
        </view>
        <view class="stat-box">
          <text class="num accent">{{ accuracy }}%</text>
          <text class="label">正确率</text>
        </view>
      </view>

      <view v-if="plan.targetTypes?.length" class="types">
        <text class="types-label">训练题型</text>
        <text v-for="t in plan.targetTypes" :key="t" class="type-tag">{{ t }}</text>
      </view>

      <text class="section-title">分析总结</text>
      <view class="card summary-card" v-if="summary">
        <view class="summary-head">
          <text :class="['level-tag', summary.level]">{{ summary.levelText }}</text>
          <text class="level-acc">正确率 {{ accuracy }}%</text>
        </view>
        <text class="summary-p">{{ summary.paragraph }}</text>
        <view v-if="summary.weakTypes.length" class="weak-row">
          <text class="weak-label">薄弱题型</text>
          <text v-for="t in summary.weakTypes" :key="t" class="weak-tag">{{ t }}</text>
        </view>
        <view class="tips">
          <text class="tips-title">建议</text>
          <text v-for="(tip, i) in summary.tips" :key="i" class="tip-line">{{ i + 1 }}. {{ tip }}</text>
        </view>
      </view>

      <text class="section-title">题目明细</text>
      <view class="card">
        <view
          v-for="(item, idx) in plan.items"
          :key="item.itemId"
          class="list-item"
          :class="{ last: idx === plan.items.length - 1 }"
          @click="openItem(item)"
        >
          <view class="content">
            <text class="q-title">第 {{ item.sortOrder }} 题 · {{ item.questionTypeName }}</text>
            <text class="q-meta">{{ preview(item.stem) }}</text>
          </view>
          <text :class="['tag', itemTagClass(item)]">{{ itemTagText(item) }}</text>
        </view>
      </view>
    </view>

    <!-- 单题分析弹层 -->
    <view v-if="active" class="mask" @click="active = null">
      <view class="sheet" @click.stop>
        <view class="sheet-top">
          <text class="sheet-title">第 {{ active.sortOrder }} 题</text>
          <text :class="['tag', itemTagClass(active)]">{{ itemTagText(active) }}</text>
        </view>
        <text class="chip">{{ active.questionTypeName }}</text>
        <view class="block">
          <text class="label">题目</text>
          <MathText :text="activeStem" />
          <view v-if="active?.cropImageUrl" class="diagram-wrap">
            <CachedImage
              img-class="diagram"
              :src="active.cropImageUrl"
              mode="widthFix"
              preview
            />
          </view>
        </view>
        <view v-if="active.options?.length" class="block">
          <text class="label">选项</text>
          <view v-for="opt in active.options" :key="opt.key" class="opt-line">
            <text class="opt-key">{{ opt.key }}.</text>
            <MathText :text="opt.text" />
          </view>
        </view>
        <view class="block">
          <text class="label">正确答案</text>
          <MathText class="ans ok" :text="active.standardAnswer || '—'" />
        </view>
        <view v-if="active.explanation" class="block">
          <text class="label">解析</text>
          <MathText class="explain" :text="active.explanation" />
        </view>
        <view class="sheet-actions">
          <button class="btn outline" @click="active = null">关闭</button>
          <button class="btn primary" @click="askAi(active.itemId)">问 AI 老师</button>
        </view>
      </view>
    </view>
  </view>
  <view v-else class="page loading"><text>{{ loadingText }}</text></view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import MathText from '@/components/MathText.vue'
import CachedImage from '@/components/CachedImage.vue'
import { getTrainingPlan, type TrainingItem, type TrainingPlan } from '@/api/training'
import { previewStem } from '@/utils/mathDisplay'
import { buildTrainingSummary } from '@/utils/trainingSummary'

const plan = ref<TrainingPlan | null>(null)
const active = ref<TrainingItem | null>(null)

const activeStem = computed(() => {
  let stem = active.value?.stem || ''
  if ((active.value?.cropImageUrl || '').trim()) {
    const idx = stem.indexOf('\n【图形】')
    if (idx >= 0) stem = stem.slice(0, idx).trim()
  }
  return stem
})

const loadingText = ref('加载中…')

const correctCount = computed(
  () => plan.value?.items.filter((i) => i.answered && i.isCorrect).length ?? 0,
)
const wrongCount = computed(
  () => plan.value?.items.filter((i) => i.answered && !i.isCorrect).length ?? 0,
)
const accuracy = computed(() => {
  const n = plan.value?.questionCount ?? 0
  if (!n) return 0
  return Math.round((correctCount.value * 100) / n)
})

const summary = computed(() => (plan.value ? buildTrainingSummary(plan.value) : null))

const timeText = computed(() => {
  const raw = plan.value?.completedAt || plan.value?.createdAt
  if (!raw) return ''
  const d = new Date(raw)
  if (Number.isNaN(d.getTime())) return ''
  return `${d.getMonth() + 1}/${d.getDate()} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
})

function preview(s: string) {
  return previewStem(s, 40)
}

function itemTagText(item: TrainingItem) {
  if (!item.answered) return '未作答'
  return item.isCorrect ? '正确' : '错误'
}

function itemTagClass(item: TrainingItem) {
  if (!item.answered) return 'pending'
  return item.isCorrect ? 'right' : 'wrong'
}

function openItem(item: TrainingItem) {
  active.value = item
}

function askAi(itemId: number) {
  active.value = null
  uni.navigateTo({ url: `/pages/chat/index?trainingItemId=${itemId}` })
}

onLoad(async (q) => {
  const id = Number(q?.id || 0)
  if (!id) {
    loadingText.value = '缺少训练参数'
    return
  }
  try {
    plan.value = await getTrainingPlan(id)
    if (plan.value.status < 2) {
      // 未完成则去继续作答
      uni.redirectTo({ url: `/pages/training/index?id=${id}` })
    }
  } catch (e: any) {
    loadingText.value = e?.message || '加载失败'
  }
})
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding-bottom: 48rpx;
}
.loading {
  text-align: center;
  padding: 120rpx 40rpx;
  color: #64748b;
}
.header {
  padding: 32rpx 40rpx 12rpx;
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
  padding: 8rpx 32rpx 0;
}
.stat-row {
  display: flex;
  gap: 16rpx;
  margin-bottom: 20rpx;
}
.stat-box {
  flex: 1;
  background: #fff;
  border-radius: 20rpx;
  padding: 28rpx 12rpx;
  text-align: center;
  box-shadow: 0 2rpx 12rpx rgba(15, 23, 42, 0.04);
}
.num {
  display: block;
  font-size: 40rpx;
  font-weight: 700;
  line-height: 1.2;
}
.num.ok {
  color: #22c55e;
}
.num.bad {
  color: #ef4444;
}
.num.accent {
  color: #2563eb;
}
.label {
  display: block;
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #64748b;
}
.types {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10rpx;
  margin-bottom: 8rpx;
}
.types-label {
  font-size: 24rpx;
  color: #94a3b8;
}
.type-tag {
  font-size: 22rpx;
  color: #2563eb;
  background: #eff6ff;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
}
.section-title {
  display: block;
  margin: 28rpx 0 16rpx;
  font-size: 30rpx;
  font-weight: 600;
  color: #1e293b;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  padding: 8rpx 28rpx;
  box-shadow: 0 2rpx 12rpx rgba(15, 23, 42, 0.04);
}
.summary-card {
  padding: 28rpx;
}
.summary-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 16rpx;
}
.level-tag {
  font-size: 24rpx;
  font-weight: 700;
  padding: 6rpx 16rpx;
  border-radius: 10rpx;
}
.level-tag.excellent {
  color: #16a34a;
  background: #f0fdf4;
}
.level-tag.good {
  color: #2563eb;
  background: #eff6ff;
}
.level-tag.weak {
  color: #ea580c;
  background: #fff7ed;
}
.level-acc {
  font-size: 24rpx;
  color: #64748b;
}
.summary-p {
  display: block;
  font-size: 28rpx;
  line-height: 1.75;
  color: #334155;
}
.weak-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10rpx;
  margin-top: 20rpx;
}
.weak-label {
  font-size: 22rpx;
  color: #94a3b8;
}
.weak-tag {
  font-size: 22rpx;
  color: #b45309;
  background: #fffbeb;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
}
.tips {
  margin-top: 20rpx;
  padding-top: 20rpx;
  border-top: 1rpx solid #f1f5f9;
}
.tips-title {
  display: block;
  font-size: 26rpx;
  font-weight: 600;
  color: #1e293b;
  margin-bottom: 10rpx;
}
.tip-line {
  display: block;
  font-size: 26rpx;
  line-height: 1.7;
  color: #64748b;
}
.list-item {
  display: flex;
  align-items: center;
  padding: 28rpx 0;
  border-bottom: 1rpx solid #f1f5f9;
}
.list-item.last {
  border-bottom: none;
}
.content {
  flex: 1;
  min-width: 0;
}
.q-title {
  display: block;
  font-size: 28rpx;
  font-weight: 500;
  color: #1e293b;
}
.q-meta {
  display: block;
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #94a3b8;
}
.tag {
  font-size: 22rpx;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
  flex-shrink: 0;
  margin-left: 12rpx;
}
.tag.right {
  color: #22c55e;
  background: #f0fdf4;
}
.tag.wrong {
  color: #ef4444;
  background: #fef2f2;
}
.tag.pending {
  color: #f59e0b;
  background: #fffbeb;
}
.mask {
  position: fixed;
  inset: 0;
  z-index: 1000;
  background: rgba(15, 23, 42, 0.45);
  display: flex;
  align-items: flex-end;
}
.sheet {
  width: 100%;
  max-height: 80vh;
  overflow-y: auto;
  background: #fff;
  border-radius: 28rpx 28rpx 0 0;
  padding: 32rpx 32rpx calc(32rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.sheet-top {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 12rpx;
}
.sheet-title {
  font-size: 34rpx;
  font-weight: 700;
  color: #0f172a;
}
.chip {
  display: inline-block;
  font-size: 22rpx;
  color: #2563eb;
  background: #eff6ff;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
  margin-bottom: 20rpx;
}
.block {
  margin-bottom: 24rpx;
}
.block .label {
  margin-bottom: 10rpx;
  font-weight: 600;
  color: #334155;
  text-align: left;
}
.diagram-wrap {
  margin-top: 16rpx;
  padding: 12rpx;
  background: #f8fafc;
  border-radius: 12rpx;
}
:deep(.diagram) {
  width: 100%;
  display: block;
  border-radius: 8rpx;
  background: #fff;
}
.opt-line {
  display: flex;
  align-items: baseline;
  gap: 8rpx;
  font-size: 28rpx;
  color: #475569;
  padding: 8rpx 0;
}
.opt-key {
  flex-shrink: 0;
  font-weight: 600;
}
.ans {
  font-size: 30rpx;
  font-weight: 600;
}
.ans.ok {
  color: #16a34a;
}
.explain {
  font-size: 28rpx;
  line-height: 1.7;
  color: #475569;
}
.sheet-actions {
  display: flex;
  gap: 16rpx;
  margin-top: 12rpx;
}
.btn {
  flex: 1;
  border-radius: 16rpx;
  font-size: 28rpx;
  font-weight: 600;
  border: none;
}
.btn::after {
  border: none;
}
.btn.primary {
  background: #2563eb;
  color: #fff;
}
.btn.outline {
  background: #f1f5f9;
  color: #475569;
}
</style>
