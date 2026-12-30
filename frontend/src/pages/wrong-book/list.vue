<template>
  <view class="page">
    <view class="header">
      <text class="title">错题本</text>
      <text class="desc">共 {{ total }} 道错题</text>
    </view>

    <view class="chips">
      <text
        v-for="c in chips"
        :key="c.key"
        :class="['chip', filter === c.key ? 'on' : '']"
        @click="setFilter(c.key)"
      >{{ c.label }}</text>
    </view>

    <view class="section">
      <view v-if="loading" class="empty">加载中…</view>
      <view v-else-if="items.length === 0" class="empty">暂无错题</view>
      <view v-else class="card">
        <view
          v-for="(item, idx) in items"
          :key="item.id"
          class="list-item"
          :class="{ last: idx === items.length - 1 }"
          @click="goDetail(item.id)"
        >
          <view class="content">
            <text class="q-title">{{ preview(item.stem) }}</text>
            <text class="meta">
              <text class="kp">{{ item.questionTypeName }}</text>
              · {{ item.errorTypeName || '待分析' }}
            </text>
          </view>
          <text :class="['tag', reviewClass(item.reviewStatus)]">{{ item.reviewStatusName }}</text>
        </view>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { listWrongQuestions, type WrongQuestionListItem } from '@/api/wrongQuestions'
import { previewStem } from '@/utils/mathDisplay'

const items = ref<WrongQuestionListItem[]>([])
const total = ref(0)
const loading = ref(true)
const filter = ref<'all' | '0' | '1' | '2'>('all')
const chips = [
  { key: 'all' as const, label: '全部' },
  { key: '0' as const, label: '待复习' },
  { key: '1' as const, label: '已复习' },
  { key: '2' as const, label: '已掌握' },
]

function preview(s: string) {
  return previewStem(s, 28)
}
function reviewClass(s: number) {
  if (s === 0) return 'pending'
  if (s === 2) return 'right'
  return 'mute'
}
function setFilter(k: typeof filter.value) {
  filter.value = k
  load()
}
function goDetail(id: number) {
  uni.navigateTo({ url: `/pages/wrong-book/detail?id=${id}` })
}

async function load() {
  loading.value = true
  try {
    const r = await listWrongQuestions({
      page: 1,
      pageSize: 50,
      reviewStatus: filter.value === 'all' ? undefined : Number(filter.value),
    })
    items.value = r.items
    total.value = r.total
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
  overflow-x: auto;
}
.chip {
  flex-shrink: 0;
  padding: 10rpx 24rpx;
  border-radius: 999rpx;
  background: #fff;
  border: 1px solid #e2e8f0;
  font-size: 24rpx;
  color: #64748b;
}
.chip.on {
  background: #dbeafe;
  color: #2563eb;
  border-color: #2563eb;
}
.section {
  padding: 16rpx 32rpx 48rpx;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  overflow: hidden;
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
.meta {
  display: block;
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #64748b;
}
.kp {
  color: #2563eb;
}
.tag {
  font-size: 22rpx;
  padding: 6rpx 14rpx;
  border-radius: 8rpx;
}
.tag.pending {
  background: #fef3c7;
  color: #d97706;
}
.tag.right {
  background: #dcfce7;
  color: #16a34a;
}
.tag.mute {
  background: #f1f5f9;
  color: #64748b;
}
.empty {
  text-align: center;
  padding: 80rpx;
  color: #94a3b8;
}
</style>
