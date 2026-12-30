<template>
  <view class="page">
    <view class="header">
      <text class="title">全部动态</text>
      <text class="desc">共 {{ total }} 条 · 每页 {{ pageSize }} 条</text>
    </view>

    <view class="section">
      <view v-if="loading" class="empty">加载中…</view>
      <view v-else-if="items.length === 0" class="empty">暂无分析动态</view>
      <view v-else class="card">
        <view
          v-for="(a, idx) in items"
          :key="(a.refId || 0) + a.type + a.at + idx"
          class="activity"
          :class="{ last: idx === items.length - 1 }"
          @click="onActivityTap(a)"
        >
          <view class="activity-top">
            <view :class="['badge', badgeClass(a)]">{{ badgeText(a) }}</view>
            <view class="content">
              <text class="a-title">{{ a.title }}</text>
              <text class="meta">{{ a.meta }}</text>
            </view>
            <text class="arrow">›</text>
          </view>
          <view v-if="hasResult(a)" class="result-row">
            <view class="stat">
              <text class="stat-num">{{ a.totalQuestions ?? 0 }}</text>
              <text class="stat-label">总题</text>
            </view>
            <view class="stat">
              <text class="stat-num ok">{{ a.correctCount ?? 0 }}</text>
              <text class="stat-label">正确</text>
            </view>
            <view class="stat">
              <text class="stat-num bad">{{ a.wrongCount ?? 0 }}</text>
              <text class="stat-label">错题</text>
            </view>
            <view class="stat">
              <text class="stat-num accent">{{ a.accuracyPercent ?? 0 }}%</text>
              <text class="stat-label">正确率</text>
            </view>
          </view>
          <view v-if="a.highlights?.length" class="hl-row">
            <text class="hl-label">主要错因</text>
            <text v-for="h in a.highlights" :key="h" class="hl-tag">{{ h }}</text>
          </view>
        </view>
      </view>

      <view v-if="totalPages > 0" class="pager">
        <button class="pager-btn" :disabled="page <= 1 || loading" @click="goPage(page - 1)">上一页</button>
        <text class="pager-info">{{ page }} / {{ totalPages }}</text>
        <button class="pager-btn" :disabled="page >= totalPages || loading" @click="goPage(page + 1)">下一页</button>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { listActivities, type DashboardActivityDto } from '@/api/reports'

const items = ref<DashboardActivityDto[]>([])
const page = ref(1)
const total = ref(0)
const pageSize = 10
const loading = ref(false)

const totalPages = computed(() =>
  total.value <= 0 ? 0 : Math.ceil(total.value / pageSize),
)

function isInProgress(a: DashboardActivityDto) {
  return a.type === 'training' && a.correctCount == null
}

function hasResult(a: DashboardActivityDto) {
  return !isInProgress(a) && a.totalQuestions != null && a.totalQuestions > 0 && a.correctCount != null
}

function badgeText(a: DashboardActivityDto) {
  if (a.type === 'homework') return '作业'
  return isInProgress(a) ? '进行中' : '训练'
}

function badgeClass(a: DashboardActivityDto) {
  if (a.type === 'homework') return 'hw'
  return isInProgress(a) ? 'ing' : 'tr'
}

function onActivityTap(a: DashboardActivityDto) {
  if (!a.refId) return
  if (a.type === 'homework') {
    uni.navigateTo({ url: `/pages/result/index?id=${a.refId}` })
    return
  }
  if (isInProgress(a)) {
    uni.navigateTo({ url: `/pages/training/index?id=${a.refId}` })
    return
  }
  uni.navigateTo({ url: `/pages/training/result?id=${a.refId}` })
}

async function load() {
  if (loading.value) return
  loading.value = true
  try {
    const r = await listActivities(page.value, pageSize)
    total.value = r.total
    items.value = r.items
    const pages = r.total <= 0 ? 0 : Math.ceil(r.total / pageSize)
    if (pages > 0 && page.value > pages) {
      page.value = pages
      const again = await listActivities(page.value, pageSize)
      total.value = again.total
      items.value = again.items
    }
  } catch (e: any) {
    uni.showToast({ title: e?.message || '加载失败', icon: 'none' })
  } finally {
    loading.value = false
  }
}

function goPage(p: number) {
  if (p < 1 || p > totalPages.value || p === page.value) return
  page.value = p
  load()
  uni.pageScrollTo({ scrollTop: 0, duration: 200 })
}

onShow(() => load())
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding-bottom: 48rpx;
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
.section {
  padding: 8rpx 32rpx 0;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  padding: 8rpx 28rpx 16rpx;
  box-shadow: 0 2rpx 12rpx rgba(15, 23, 42, 0.04);
}
.activity {
  padding: 24rpx 0;
  border-bottom: 1rpx solid #f1f5f9;
}
.activity.last {
  border-bottom: none;
}
.activity-top {
  display: flex;
  align-items: flex-start;
  gap: 16rpx;
}
.badge {
  flex-shrink: 0;
  margin-top: 4rpx;
  font-size: 20rpx;
  padding: 4rpx 12rpx;
  border-radius: 8rpx;
  font-weight: 600;
}
.badge.hw {
  color: #2563eb;
  background: #eff6ff;
}
.badge.tr {
  color: #0d9488;
  background: #f0fdfa;
}
.badge.ing {
  color: #ea580c;
  background: #fff7ed;
}
.content {
  flex: 1;
  min-width: 0;
}
.a-title {
  display: block;
  font-size: 28rpx;
  color: #1e293b;
  font-weight: 600;
}
.meta {
  display: block;
  margin-top: 6rpx;
  font-size: 24rpx;
  color: #94a3b8;
}
.arrow {
  color: #cbd5e1;
  font-size: 36rpx;
  margin-left: 8rpx;
}
.result-row {
  display: flex;
  margin-top: 20rpx;
  margin-left: 68rpx;
  padding: 16rpx 12rpx;
  background: #f8fafc;
  border-radius: 16rpx;
}
.stat {
  flex: 1;
  text-align: center;
}
.stat-num {
  display: block;
  font-size: 30rpx;
  font-weight: 700;
  color: #334155;
  line-height: 1.2;
}
.stat-num.ok {
  color: #22c55e;
}
.stat-num.bad {
  color: #ef4444;
}
.stat-num.accent {
  color: #2563eb;
}
.stat-label {
  display: block;
  margin-top: 4rpx;
  font-size: 20rpx;
  color: #94a3b8;
}
.hl-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10rpx;
  margin-top: 16rpx;
  margin-left: 68rpx;
}
.hl-label {
  font-size: 22rpx;
  color: #94a3b8;
}
.hl-tag {
  font-size: 22rpx;
  color: #b45309;
  background: #fffbeb;
  padding: 4rpx 14rpx;
  border-radius: 8rpx;
}
.empty {
  text-align: center;
  color: #94a3b8;
  font-size: 28rpx;
  padding: 80rpx 0;
}
.pager {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-top: 28rpx;
  gap: 16rpx;
}
.pager-btn {
  flex: 1;
  height: 76rpx;
  line-height: 76rpx;
  background: #fff;
  color: #2563eb;
  font-size: 28rpx;
  font-weight: 600;
  border-radius: 16rpx;
  border: none;
  margin: 0;
}
.pager-btn[disabled] {
  color: #94a3b8;
  background: #e2e8f0;
}
.pager-btn::after {
  border: none;
}
.pager-info {
  min-width: 120rpx;
  text-align: center;
  font-size: 26rpx;
  color: #64748b;
}
</style>
