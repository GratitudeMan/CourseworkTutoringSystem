<template>
  <view class="page">
    <view class="header">
      <text class="title">靶向训练</text>
      <text class="desc">{{ headerDesc }}</text>
    </view>

    <view class="chips">
      <text
        v-for="c in chips"
        :key="c.key"
        :class="['chip', tab === c.key ? 'on' : '']"
        @click="setTab(c.key)"
      >{{ c.label }}</text>
    </view>

    <view class="section">
      <view v-if="loading" class="empty">加载中…</view>
      <view v-else-if="items.length === 0" class="empty">
        <text>{{ emptyText }}</text>
        <button v-if="tab === 'unfinished'" class="btn-primary" @click="openNew">开始新训练</button>
      </view>
      <view v-else class="card">
        <view
          v-for="(item, idx) in items"
          :key="item.id"
          class="list-item"
          :class="{ last: idx === items.length - 1 }"
        >
          <view class="content" @click="onItemTap(item)">
            <text class="q-title">{{ item.title }}</text>
            <text class="meta">
              <text v-if="item.targetTypes?.length" class="kp">{{ item.targetTypes.join(' · ') }}</text>
              <text v-if="item.targetTypes?.length"> · </text>
              {{ progressText(item) }}
              · {{ timeText(item) }}
            </text>
          </view>
          <view class="actions" v-if="tab === 'unfinished'">
            <text class="link" @click.stop="continueTrain(item)">继续</text>
            <text class="link mute" @click.stop="abandon(item)">放弃</text>
          </view>
          <text v-else class="tag right">{{ item.statusName }}</text>
        </view>
      </view>
    </view>

    <view class="footer">
      <button class="btn-primary" @click="openNew">开始新训练</button>
    </view>

    <TrainTypePicker v-model="showTypePicker" @confirm="startWithTypes" />

    <view v-if="abandonTarget" class="dialog-mask" @click="cancelAbandon">
      <view class="dialog" @click.stop>
        <view class="dialog-icon-wrap">
          <text class="dialog-icon">!</text>
        </view>
        <text class="dialog-title">放弃这份训练？</text>
        <text class="dialog-desc">放弃后不会出现在未完成或已完成列表中，进度也会丢掉。</text>
        <view class="dialog-actions">
          <button class="dialog-btn ghost" :disabled="abandoning" @click="cancelAbandon">再想想</button>
          <button class="dialog-btn danger" :loading="abandoning" @click="confirmAbandon">确认放弃</button>
        </view>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import TrainTypePicker from '@/components/TrainTypePicker.vue'
import { listHomeworks } from '@/api/homework'
import {
  abandonTrainingPlan,
  listTrainingPlans,
  type TrainingPlanListItem,
} from '@/api/training'

const tab = ref<'unfinished' | 'finished'>('unfinished')
const items = ref<TrainingPlanListItem[]>([])
const unfinishedTotal = ref(0)
const finishedTotal = ref(0)
const loading = ref(true)
const showTypePicker = ref(false)
const latestHomeworkId = ref(0)
const abandonTarget = ref<TrainingPlanListItem | null>(null)
const abandoning = ref(false)

const chips = computed(() => [
  { key: 'unfinished' as const, label: `未完成 ${unfinishedTotal.value}` },
  { key: 'finished' as const, label: `已完成 ${finishedTotal.value}` },
])

const headerDesc = computed(() =>
  tab.value === 'unfinished' ? '继续未做完的练习，或开始新训练' : '已真正做完的训练包',
)

const emptyText = computed(() =>
  tab.value === 'unfinished' ? '暂无未完成训练' : '完成一包后会出现在这里',
)

function progressText(item: TrainingPlanListItem) {
  if (tab.value === 'finished') {
    return `正确 ${item.correctCount}/${item.questionCount}`
  }
  return `${item.completedCount}/${item.questionCount} 题`
}

function timeText(item: TrainingPlanListItem) {
  const raw = tab.value === 'finished' ? item.completedAt || item.createdAt : item.createdAt
  const d = new Date(raw)
  if (Number.isNaN(d.getTime())) return ''
  const now = new Date()
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  const day = new Date(d.getFullYear(), d.getMonth(), d.getDate())
  const diff = (today.getTime() - day.getTime()) / 86400000
  if (diff === 0) {
    return `今天 ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
  }
  if (diff === 1) return '昨天'
  return `${d.getMonth() + 1}/${d.getDate()}`
}

function setTab(k: typeof tab.value) {
  tab.value = k
  load()
}

function continueTrain(item: TrainingPlanListItem) {
  uni.navigateTo({ url: `/pages/training/index?id=${item.id}` })
}

function onItemTap(item: TrainingPlanListItem) {
  if (tab.value === 'unfinished') {
    continueTrain(item)
    return
  }
  uni.navigateTo({ url: `/pages/training/index?id=${item.id}` })
}

function abandon(item: TrainingPlanListItem) {
  abandonTarget.value = item
}

function cancelAbandon() {
  if (abandoning.value) return
  abandonTarget.value = null
}

async function confirmAbandon() {
  const item = abandonTarget.value
  if (!item || abandoning.value) return
  abandoning.value = true
  try {
    await abandonTrainingPlan(item.id)
    abandonTarget.value = null
    uni.showToast({ title: '已放弃', icon: 'none' })
    await load()
  } catch (e: any) {
    uni.showToast({ title: e?.message || '操作失败', icon: 'none' })
  } finally {
    abandoning.value = false
  }
}

async function openNew() {
  if (!latestHomeworkId.value) {
    await refreshHomework()
  }
  if (!latestHomeworkId.value) {
    uni.showToast({ title: '请先完成一份作业分析', icon: 'none' })
    return
  }
  showTypePicker.value = true
}

function startWithTypes(types: number[]) {
  if (!latestHomeworkId.value) {
    uni.showToast({ title: '请先完成一份作业分析', icon: 'none' })
    return
  }
  uni.navigateTo({
    url: `/pages/training/index?homeworkId=${latestHomeworkId.value}&types=${types.join(',')}&forceNew=1`,
  })
}

async function refreshHomework() {
  try {
    const list = await listHomeworks(1, 1)
    const first = list?.items?.find((h) => h.status === 'done') || list?.items?.[0]
    latestHomeworkId.value = first?.id || 0
  } catch {
    latestHomeworkId.value = 0
  }
}

async function load() {
  loading.value = true
  try {
    const [cur, other] = await Promise.all([
      listTrainingPlans(tab.value, 1, 50),
      listTrainingPlans(tab.value === 'unfinished' ? 'finished' : 'unfinished', 1, 1),
      refreshHomework(),
    ])
    items.value = cur.items
    if (tab.value === 'unfinished') {
      unfinishedTotal.value = cur.total
      finishedTotal.value = other.total
    } else {
      finishedTotal.value = cur.total
      unfinishedTotal.value = other.total
    }
  } catch (e: any) {
    uni.showToast({ title: e?.message || '加载失败', icon: 'none' })
  } finally {
    loading.value = false
  }
}

onShow(() => load())
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding-bottom: 160rpx;
}
.header {
  padding: 32rpx 40rpx 12rpx;
}
.title {
  display: block;
  font-size: 44rpx;
  font-weight: 700;
  color: #1e293b;
}
.desc {
  display: block;
  margin-top: 8rpx;
  font-size: 26rpx;
  color: #64748b;
}
.chips {
  display: flex;
  gap: 12rpx;
  padding: 12rpx 32rpx 8rpx;
}
.chip {
  padding: 12rpx 28rpx;
  border-radius: 999rpx;
  font-size: 26rpx;
  color: #64748b;
  background: #e2e8f0;
}
.chip.on {
  background: #2563eb;
  color: #fff;
}
.section {
  padding: 16rpx 32rpx 0;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  padding: 8rpx 28rpx;
  box-shadow: 0 2rpx 12rpx rgba(15, 23, 42, 0.04);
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
  font-size: 30rpx;
  font-weight: 500;
  color: #1e293b;
}
.meta {
  display: block;
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #94a3b8;
}
.kp {
  color: #2563eb;
}
.actions {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 12rpx;
  margin-left: 16rpx;
}
.link {
  font-size: 26rpx;
  color: #2563eb;
}
.link.mute {
  color: #94a3b8;
}
.tag {
  font-size: 22rpx;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
  margin-left: 12rpx;
}
.tag.right {
  color: #22c55e;
  background: #f0fdf4;
}
.empty {
  text-align: center;
  color: #94a3b8;
  font-size: 28rpx;
  padding: 80rpx 0;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 24rpx;
}
.footer {
  position: fixed;
  left: 0;
  right: 0;
  bottom: 0;
  padding: 24rpx 32rpx calc(24rpx + env(safe-area-inset-bottom));
  background: linear-gradient(180deg, rgba(248, 250, 252, 0), #f8fafc 30%);
}
.btn-primary {
  background: #2563eb;
  color: #fff;
  border-radius: 16rpx;
  font-size: 30rpx;
  border: none;
}
.btn-primary::after {
  border: none;
}
.dialog-mask {
  position: fixed;
  inset: 0;
  z-index: 1100;
  background: rgba(15, 23, 42, 0.48);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 48rpx;
  box-sizing: border-box;
}
.dialog {
  width: 100%;
  max-width: 620rpx;
  background: #fff;
  border-radius: 28rpx;
  padding: 48rpx 40rpx 36rpx;
  box-shadow: 0 24rpx 64rpx rgba(15, 23, 42, 0.18);
  text-align: center;
}
.dialog-icon-wrap {
  width: 88rpx;
  height: 88rpx;
  margin: 0 auto 24rpx;
  border-radius: 50%;
  background: #fff7ed;
  display: flex;
  align-items: center;
  justify-content: center;
}
.dialog-icon {
  width: 48rpx;
  height: 48rpx;
  line-height: 48rpx;
  border-radius: 50%;
  background: #f97316;
  color: #fff;
  font-size: 32rpx;
  font-weight: 700;
}
.dialog-title {
  display: block;
  font-size: 34rpx;
  font-weight: 700;
  color: #0f172a;
}
.dialog-desc {
  display: block;
  margin: 16rpx 0 40rpx;
  font-size: 26rpx;
  line-height: 1.65;
  color: #64748b;
}
.dialog-actions {
  display: flex;
  gap: 16rpx;
}
.dialog-btn {
  flex: 1;
  height: 84rpx;
  line-height: 84rpx;
  border-radius: 16rpx;
  font-size: 28rpx;
  font-weight: 600;
  margin: 0;
  padding: 0;
  border: none;
}
.dialog-btn::after {
  border: none;
}
.dialog-btn.ghost {
  background: #f1f5f9;
  color: #475569;
}
.dialog-btn.danger {
  background: #ef4444;
  color: #fff;
}
</style>
