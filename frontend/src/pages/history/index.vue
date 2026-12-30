<template>
  <view class="page">
    <view class="header">
      <text class="title">作业历史</text>
      <text class="desc">点标题看结果或进度；失败可看原因并重新分析；点「训练」按错因出变式题</text>
    </view>
    <view class="section">
      <view v-if="loading" class="empty">加载中…</view>
      <view v-else-if="items.length === 0" class="empty">暂无作业</view>
      <view v-else class="card">
        <view
          v-for="(h, idx) in items"
          :key="h.id"
          class="list-item"
          :class="{ last: idx === items.length - 1 }"
        >
          <view class="main" @click="openResult(h)">
            <text class="icon">📝</text>
            <view class="content">
              <text class="q-title">{{ h.title || '未命名作业' }}</text>
              <text class="meta">
                {{ h.subject }} · {{ h.totalQuestions }} 题 · 错 {{ h.wrongCount }} ·
                <text :class="['st', statusTone(h.status)]">{{ statusLabel(h) }}</text>
              </text>
              <text v-if="h.status === 'failed' && h.errorMessage" class="fail-hint">{{ h.errorMessage }}</text>
            </view>
          </view>
          <text
            v-if="h.status === 'done'"
            class="train"
            @click.stop="startTrain(h)"
          >训练</text>
          <text
            v-else-if="h.status === 'failed'"
            class="retry"
            @click.stop="retryItem(h)"
          >重试</text>
          <text class="del" @click.stop="confirmDelete(h)">删除</text>
        </view>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import {
  deleteHomework,
  getLatestTaskByHomework,
  listHomeworks,
  retryHomework,
  type HomeworkListItem,
} from '@/api/homework'
import { removeCachedByHomework } from '@/utils/imageCache'
import { clearPendingAnalysis, setPendingAnalysis } from '@/utils/pendingAnalysis'
import { formatSystemBusyToast, isSystemBusyError } from '@/utils/request'

const items = ref<HomeworkListItem[]>([])
const loading = ref(true)
const deletingId = ref(0)
const retryingId = ref(0)

async function load() {
  loading.value = true
  try {
    items.value = (await listHomeworks(1, 30)).items
  } catch (e: any) {
    uni.showToast({ title: e?.message || '加载失败', icon: 'none' })
  } finally {
    loading.value = false
  }
}

function statusLabel(h: HomeworkListItem) {
  const s = h.status
  if (s === 'done') return '已完成'
  if (s === 'failed') return '失败'
  if (s === 'queued' || h.stage === 'queued') return '排队中'
  if (s === 'processing') return '分析中'
  if (s === 'pending') return '待处理'
  return s
}

function statusTone(s: string) {
  if (s === 'done') return 'ok'
  if (s === 'failed') return 'fail'
  if (s === 'queued') return 'queue'
  if (s === 'processing') return 'busy'
  return ''
}

async function openResult(h: HomeworkListItem) {
  if (h.status === 'done' || h.status === 'failed') {
    uni.navigateTo({ url: `/pages/result/index?id=${h.id}` })
    return
  }
  try {
    const t = h.taskId
      ? { taskId: h.taskId, homeworkId: h.id }
      : await getLatestTaskByHomework(h.id)
    uni.navigateTo({
      url: `/pages/progress/index?taskId=${t.taskId}&homeworkId=${t.homeworkId || h.id}`,
    })
  } catch {
    uni.showToast({ title: '仍在处理中', icon: 'none' })
  }
}

async function retryItem(h: HomeworkListItem) {
  if (retryingId.value) return
  retryingId.value = h.id
  try {
    const r = await retryHomework(h.id)
    setPendingAnalysis(r.taskId, r.homeworkId)
    uni.showToast({ title: '已重新提交', icon: 'success' })
    uni.navigateTo({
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
    retryingId.value = 0
  }
}

function startTrain(h: HomeworkListItem) {
  if (h.status !== 'done') {
    uni.showToast({ title: '作业尚未完成分析', icon: 'none' })
    return
  }
  uni.navigateTo({
    url: `/pages/training/index?homeworkId=${h.id}&fromWrongs=1&forceNew=1`,
  })
}

function confirmDelete(h: HomeworkListItem) {
  if (deletingId.value) return
  uni.showModal({
    title: '删除作业',
    content: `确定删除「${h.title || '未命名作业'}」吗？删除后不可恢复。`,
    confirmText: '删除',
    confirmColor: '#dc2626',
    success: async (res) => {
      if (!res.confirm) return
      deletingId.value = h.id
      try {
        await deleteHomework(h.id)
        try {
          removeCachedByHomework(h.id)
        } catch {
          /* ignore */
        }
        clearPendingAnalysis(h.id)
        items.value = items.value.filter((x) => x.id !== h.id)
        uni.showToast({ title: '已删除', icon: 'success' })
      } catch (e: any) {
        uni.showToast({ title: e?.message || '删除失败', icon: 'none' })
      } finally {
        deletingId.value = 0
      }
    },
  })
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
}
.desc {
  display: block;
  margin-top: 8rpx;
  color: #64748b;
  font-size: 26rpx;
}
.section {
  padding: 16rpx 32rpx;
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
.main {
  flex: 1;
  display: flex;
  align-items: center;
  min-width: 0;
}
.icon {
  width: 72rpx;
  height: 72rpx;
  margin-right: 20rpx;
  background: #dbeafe;
  border-radius: 16rpx;
  text-align: center;
  line-height: 72rpx;
}
.content {
  flex: 1;
  min-width: 0;
}
.q-title {
  display: block;
  font-weight: 600;
  font-size: 30rpx;
}
.meta {
  display: block;
  margin-top: 6rpx;
  font-size: 24rpx;
  color: #64748b;
}
.st.ok {
  color: #16a34a;
}
.st.fail {
  color: #dc2626;
}
.st.queue {
  color: #d97706;
}
.st.busy {
  color: #2563eb;
}
.fail-hint {
  display: block;
  margin-top: 6rpx;
  font-size: 22rpx;
  color: #b91c1c;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.train,
.retry {
  flex-shrink: 0;
  margin-left: 12rpx;
  padding: 10rpx 22rpx;
  background: #2563eb;
  color: #fff;
  font-size: 24rpx;
  font-weight: 600;
  border-radius: 999rpx;
}
.retry {
  background: #ea580c;
}
.del {
  flex-shrink: 0;
  margin-left: 12rpx;
  padding: 10rpx 20rpx;
  color: #dc2626;
  font-size: 24rpx;
  font-weight: 600;
}
.empty {
  text-align: center;
  padding: 80rpx;
  color: #94a3b8;
}
</style>
