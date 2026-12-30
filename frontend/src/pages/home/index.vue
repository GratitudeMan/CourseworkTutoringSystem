<template>
  <view class="page" :style="pagePadStyle">
    <view class="hello-block" :style="helloPadStyle">
      <text class="hello">{{ helloText }}</text>
      <text class="sub">智能分析作业，精准辅导提升学习效率</text>
    </view>

    <button class="cta" :loading="uploading" @click="chooseAndUpload">
      <image class="cta-icon" src="/static/icons/camera.png" mode="aspectFit" />
      <text class="cta-text">拍作业 / 选图片</text>
    </button>
    <text v-if="quotaHint" class="quota-hint" @click="onQuotaHintTap">{{ quotaHint }}</text>

    <view class="card form-card">
      <view class="form-row">
        <text class="flabel">学科</text>
        <picker
          class="picker-wrap"
          mode="selector"
          :range="subjects"
          :value="subjectIndex"
          @change="onSubjectChange"
        >
          <view class="field-box">
            <text class="field-val">{{ subjects[subjectIndex] }}</text>
            <text class="field-arrow">▼</text>
          </view>
        </picker>
      </view>
      <view class="form-row last">
        <text class="flabel">备注 (可选)</text>
        <view class="field-box input-box">
          <input
            v-model="title"
            class="field-input"
            placeholder="如：第5页第2题"
            placeholder-class="ph"
          />
        </view>
      </view>
      <view v-if="fileHint" class="hint">{{ fileHint }}</view>
      <view v-if="previewPaths.length" class="previews">
        <image
          v-for="(src, idx) in previewPaths"
          :key="idx"
          class="thumb"
          :src="src"
          mode="aspectFill"
        />
      </view>
      <button
        v-if="ossKeys.length"
        class="submit"
        :disabled="submitting"
        :loading="submitting"
        @click="submitHomework"
      >
        提交分析
      </button>
    </view>

    <view v-if="pendingList.length" class="section pending-section">
      <view class="section-head">
        <text class="section-title">分析任务</text>
        <text class="more">{{ pendingList.length }} 个进行中</text>
      </view>
      <view class="card">
        <view
          v-for="(p, idx) in pendingList"
          :key="p.taskId"
          class="pending-row"
          :class="{ last: idx === pendingList.length - 1 }"
          @click="openPendingItem(p)"
        >
          <view class="pending-icon-wrap">
            <image class="pending-icon" src="/static/icons/refresh.png" mode="aspectFit" />
          </view>
          <view class="pending-main">
            <view class="pending-title-row">
              <text class="pending-title">作业 #{{ p.homeworkId }}</text>
              <text class="pending-pct">{{ p.progress }}%</text>
            </view>
            <text class="pending-meta">{{ stageText(p.stage, p.status) }}</text>
            <view class="pending-bar">
              <view class="pending-fill" :style="{ width: p.progress + '%' }" />
            </view>
          </view>
          <text class="pending-go">详情 ›</text>
        </view>
      </view>
    </view>

    <view class="section fav-section">
      <view class="section-head">
        <text class="section-title">我的收藏</text>
        <text class="more" @click="goAppsTab">去添加 ›</text>
      </view>
      <view class="card fav-card">
        <scroll-view v-if="favoriteApps.length" class="fav-scroll" scroll-x enable-flex>
          <view
            v-for="app in favoriteApps"
            :key="app.id"
            class="fav-item"
            @click="openApp(app.url)"
            @longpress="onRemoveFav(app.id, app.title)"
          >
            <view class="fav-icon-wrap">
              <image class="fav-icon" :src="app.icon" mode="aspectFit" />
            </view>
            <text class="fav-name">{{ app.title }}</text>
          </view>
        </scroll-view>
        <view v-else class="fav-empty" @click="goAppsTab">
          <text class="fav-empty-text">还没有收藏，去「应用」点星标添加</text>
        </view>
      </view>
    </view>

    <view class="section">
      <view class="section-head">
        <text class="section-title">最近作业</text>
        <text class="more" @click="goHistory">全部 ›</text>
      </view>
      <view v-if="recentItems.length" class="card">
        <view
          v-for="item in recentItems"
          :key="item.id"
          class="recent-item"
          @click="openHomework(item)"
        >
          <view :class="['recent-thumb', thumbTone(item.subject)]">
            <text class="recent-thumb-text">{{ (item.subject || '作').slice(0, 1) }}</text>
          </view>
          <view class="recent-main">
            <text class="recent-title">{{ item.title || '家庭作业' }}</text>
            <text class="recent-meta">上传时间：{{ formatUploadTime(item.submittedAt) }}</text>
          </view>
          <text :class="['recent-status', statusClass(item)]">{{ statusText(item) }} ›</text>
        </view>
      </view>
      <view v-else class="card empty">
        <view class="empty-dot" />
        <text class="empty-title">还没有作业记录</text>
        <text class="empty-sub">拍一张开始吧</text>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onHide, onShow } from '@dcloudio/uni-app'
import { createHomework, getAnalysisQuota, getTaskStatus, listHomeworks, uploadHomeworkFile } from '@/api/homework'
import { putImageFromLocalFile, tagCachedHomework } from '@/utils/imageCache'
import { getStudentMe } from '@/api/students'
import { goLoginPage, hasValidToken, ensureLogin } from '@/utils/auth'
import type { AppItem } from '@/utils/appCatalog'
import { listFavoriteApps, toggleFavorite } from '@/utils/favorites'
import {
  clearPendingAnalysis,
  listPendingAnalyses,
  setPendingAnalysis,
  type PendingAnalysis,
} from '@/utils/pendingAnalysis'
import { getCustomNavRightPadding, getCustomNavTopPadding } from '@/utils/safeArea'
import { syncProfileGate } from '@/utils/studentProfile'
import { formatSystemBusyToast, isSystemBusyError } from '@/utils/request'

const subjects = ['数学', '语文', '英语', '物理', '化学']
const subjectIndex = ref(0)
const title = ref('')
const ossKeys = ref<string[]>([])
const previewPaths = ref<string[]>([])
const fileHint = ref('')
const quotaHint = ref('')
const uploading = ref(false)
const submitting = ref(false)
const nickName = ref('')
const pendingList = ref<
  Array<PendingAnalysis & { progress: number; stage: string; status: string }>
>([])
const pageTopPx = ref(88)
const helloRightPx = ref(24)
const favoriteApps = ref<AppItem[]>([])
const recentItems = ref<
  Array<{
    id: number
    title?: string | null
    subject: string
    status: string
    submittedAt: string
    stage?: string | null
    taskId?: number | null
    errorMessage?: string | null
  }>
>([])
let pendingTimer: ReturnType<typeof setInterval> | null = null

const helloText = computed(() => (nickName.value ? `你好，${nickName.value}` : '你好'))
const pagePadStyle = computed(() => ({
  paddingTop: `${pageTopPx.value}px`,
}))
const helloPadStyle = computed(() => ({
  paddingRight: `${helloRightPx.value}px`,
}))

function stageText(stage: string, status: string) {
  if (status === 'queued' || stage === 'queued') return '排队中'
  const page = /^page:(\d+)\/(\d+)$/.exec(stage || '')
  if (page) {
    const done = Number(page[1])
    const total = Number(page[2])
    if (done <= 0) return `准备分析共 ${total} 页`
    if (done >= total) return `已完成 ${total}/${total} 页`
    return `已完成 ${done}/${total} 页`
  }
  const map: Record<string, string> = {
    queued: '排队中',
    ocr: '正在识别题目',
    judging: '正在判题',
    diagnosing: '正在分析错因',
    analyzing: '分析中',
    done: '分析完成',
    failed: '分析失败',
  }
  return map[stage] || (status === 'processing' ? '分析中' : '分析进行中')
}

function layoutSafeArea() {
  pageTopPx.value = getCustomNavTopPadding(10)
  helloRightPx.value = getCustomNavRightPadding()
}

function stopPendingPoll() {
  if (pendingTimer) {
    clearInterval(pendingTimer)
    pendingTimer = null
  }
}

function startPendingPoll() {
  stopPendingPoll()
  if (!pendingList.value.length) return
  pendingTimer = setInterval(() => {
    refreshPending()
  }, 30000)
}

onShow(async () => {
  layoutSafeArea()
  if (!hasValidToken()) {
    goLoginPage()
    return
  }
  try {
    await ensureLogin()
    const me = await getStudentMe().catch(() => null)
    if (!syncProfileGate(me)) {
      uni.reLaunch({ url: '/pages/onboarding/index' })
      return
    }
    nickName.value = me?.nickName?.trim() || ''
  } catch {
    // ignore
  }
  await loadRecent()
  await refreshPending()
  startPendingPoll()
  await loadQuota()
  loadFavorites()
})

onHide(() => {
  stopPendingPoll()
})

function formatQuotaHint(q: {
  limit: number
  used: number
  remaining: number
  unlimited?: boolean
  personalLlmEnabled?: boolean
}) {
  if (q.unlimited || q.personalLlmEnabled) {
    return '已启用个人模型：分析不限平台次数（走你配置的云端 API，点此可查看设置）'
  }
  if (q.remaining <= 0) {
    return `今日平台分析次数已用完（${q.used}/${q.limit}）。点此配置个人模型可不限次 · 失败不占次`
  }
  return `今日还可分析 ${q.remaining} 次（平台 ${q.used}/${q.limit}）。想多拍可点此配置个人模型 · 约需 2～3 分钟/次`
}

function onQuotaHintTap() {
  uni.navigateTo({ url: '/pages/settings/llm' })
}

async function loadQuota() {
  try {
    const q = await getAnalysisQuota()
    quotaHint.value = formatQuotaHint(q)
  } catch {
    quotaHint.value = ''
  }
}

function loadFavorites() {
  favoriteApps.value = listFavoriteApps()
}

function openApp(url: string) {
  uni.navigateTo({ url })
}

function goAppsTab() {
  uni.switchTab({ url: '/pages/apps/index' })
}

function onRemoveFav(appId: string, title: string) {
  uni.showModal({
    title: '取消收藏',
    content: `将「${title}」从首页收藏移除？`,
    success: (r) => {
      if (!r.confirm) return
      toggleFavorite(appId)
      loadFavorites()
      uni.showToast({ title: '已移除', icon: 'none' })
    },
  })
}

async function loadRecent() {
  try {
    const res = await listHomeworks(1, 2)
    recentItems.value = res.items || []
  } catch {
    recentItems.value = []
  }
}

function formatUploadTime(iso?: string | null) {
  if (!iso) return ''
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return ''
  const now = new Date()
  const startToday = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  const startThat = new Date(d.getFullYear(), d.getMonth(), d.getDate())
  const diffDays = Math.round((startToday.getTime() - startThat.getTime()) / 86400000)
  const hm = `${`${d.getHours()}`.padStart(2, '0')}:${`${d.getMinutes()}`.padStart(2, '0')}`
  if (diffDays === 0) return `今天 ${hm}`
  if (diffDays === 1) return `昨天 ${hm}`
  return `${d.getMonth() + 1}月${d.getDate()}日 ${hm}`
}

function statusText(item: { status: string; stage?: string | null }) {
  const s = String(item.status || '')
  if (s === '2' || s === '完成' || s === 'done') return '已完成'
  if (s === '3' || s === '失败' || s === 'failed') return '失败'
  if (s === 'queued' || item.stage === 'queued') return '排队中'
  if (s === '1' || s === '处理中' || s === 'processing') return '分析中'
  return s || '待处理'
}

function statusClass(item: { status: string; stage?: string | null }) {
  const t = statusText(item)
  if (t === '已完成') return 'ok'
  if (t === '失败') return 'fail'
  if (t === '排队中') return 'queue'
  if (t === '分析中') return 'busy'
  return ''
}

function thumbTone(subject?: string) {
  if (subject === '语文') return 'tone-cn'
  if (subject === '英语') return 'tone-en'
  if (subject === '物理') return 'tone-phy'
  if (subject === '化学') return 'tone-chem'
  return 'tone-math'
}

function openHomework(item: {
  id: number
  status: string
  taskId?: number | null
}) {
  const s = String(item.status || '')
  if (s === 'done' || s === '完成' || s === '2') {
    uni.navigateTo({ url: `/pages/result/index?id=${item.id}` })
    return
  }
  if (s === 'failed' || s === '失败' || s === '3') {
    uni.navigateTo({ url: `/pages/result/index?id=${item.id}` })
    return
  }
  if (s === 'processing' || s === 'queued' || s === '处理中' || s === '1') {
    const fromList = pendingList.value.find((p) => p.homeworkId === item.id)
    const taskId = fromList?.taskId || item.taskId
    if (taskId) {
      uni.navigateTo({
        url: `/pages/progress/index?taskId=${taskId}&homeworkId=${item.id}`,
      })
      return
    }
    openPendingItem(pendingList.value[0])
    return
  }
  uni.navigateTo({ url: '/pages/history/index' })
}

function goHistory() {
  uni.navigateTo({ url: '/pages/history/index' })
}

async function refreshPending() {
  const stored = listPendingAnalyses()
  if (!stored.length) {
    // 也从最近列表里补进行中的任务，避免只记了本地一条
    const fromRecent = recentItems.value.filter(
      (x) => x.status === 'processing' || x.status === 'queued' || x.status === 'pending',
    )
    if (!fromRecent.length) {
      pendingList.value = []
      stopPendingPoll()
      return
    }
  }

  const seeds = stored.length
    ? stored
    : recentItems.value
        .filter((x) => x.status === 'processing' || x.status === 'queued')
        .map((x) => ({
          taskId: Number(x.taskId || 0),
          homeworkId: x.id,
        }))
        .filter((x) => x.taskId && x.homeworkId)

  const next: Array<PendingAnalysis & { progress: number; stage: string; status: string }> = []
  let completedHw = 0
  let failedMsg = ''

  for (const item of seeds) {
    try {
      const t = await getTaskStatus(item.taskId)
      if (t.status === 'done') {
        clearPendingAnalysis(t.homeworkId)
        completedHw = t.homeworkId
        continue
      }
      if (t.status === 'failed') {
        clearPendingAnalysis(t.homeworkId)
        failedMsg = t.errorMessage || '分析失败，请重试'
        continue
      }
      setPendingAnalysis(t.taskId, t.homeworkId)
      next.push({
        taskId: t.taskId,
        homeworkId: t.homeworkId,
        progress: Math.max(0, Math.min(100, Number(t.progress) || 0)),
        stage: t.stage || '',
        status: t.status,
      })
    } catch {
      next.push({
        ...item,
        progress: 0,
        stage: 'queued',
        status: 'queued',
      })
    }
  }

  pendingList.value = next
  if (!next.length) stopPendingPoll()
  else startPendingPoll()

  if (completedHw) {
    uni.showModal({
      title: '分析已完成',
      content: '可以查看作业结果了',
      confirmText: '去查看',
      success: (res) => {
        if (res.confirm) {
          uni.navigateTo({ url: `/pages/result/index?id=${completedHw}` })
        }
      },
    })
    await loadRecent()
  } else if (failedMsg) {
    uni.showModal({
      title: '分析失败',
      content: failedMsg,
      confirmText: '去查看',
      cancelText: '知道了',
      success: (res) => {
        if (res.confirm) goHistory()
      },
    })
    await loadRecent()
  }
}

function openPendingItem(p?: PendingAnalysis | null) {
  if (!p?.taskId) return
  uni.navigateTo({
    url: `/pages/progress/index?taskId=${p.taskId}&homeworkId=${p.homeworkId}`,
  })
}

function onSubjectChange(e: { detail: { value: string } }) {
  subjectIndex.value = Number(e.detail.value)
}

function compressHomeworkImage(src: string): Promise<string> {
  return new Promise((resolve) => {
    uni.compressImage({
      src,
      quality: 80,
      compressedWidth: 1600,
      success: (r) => resolve(r.tempFilePath || src),
      fail: () => resolve(src),
    })
  })
}

function chooseAndUpload() {
  void (async () => {
    let remaining = 3
    try {
      const q = await getAnalysisQuota()
      remaining = q.unlimited || q.personalLlmEnabled ? Number.MAX_SAFE_INTEGER : q.remaining
      quotaHint.value = formatQuotaHint(q)
      if (remaining <= 0) {
        uni.showToast({ title: `今日分析次数已用完（上限 ${q.limit} 次）`, icon: 'none' })
        return
      }
    } catch {
      // backend will still enforce
    }

    uni.chooseImage({
      count: 5,
      sizeType: ['compressed'],
      sourceType: ['album', 'camera'],
      success: async (res) => {
        const paths = (res.tempFilePaths || []).filter(Boolean)
        if (!paths.length) return
        uploading.value = true
        previewPaths.value = paths
        ossKeys.value = []
        fileHint.value = `上传中 0/${paths.length}…`
        const keys: string[] = []
        try {
          for (let i = 0; i < paths.length; i++) {
            fileHint.value = `压缩并上传 ${i + 1}/${paths.length}…`
            const uploadPath = await compressHomeworkImage(paths[i])
            const r = await uploadHomeworkFile(uploadPath)
            keys.push(r.ossKey)
            try {
              await putImageFromLocalFile(r.ossKey, uploadPath)
            } catch {
              /* 本地缓存失败不影响上传 */
            }
          }
          ossKeys.value = keys
          fileHint.value = `已选 ${keys.length} 张，可提交分析`
          uni.showToast({ title: `已上传 ${keys.length}张`, icon: 'success' })
          await loadQuota()
        } catch (e: any) {
          ossKeys.value = keys
          fileHint.value = keys.length
            ? `已上传 ${keys.length}/${paths.length}张，部分失败`
            : ''
          if (!keys.length) previewPaths.value = []
          uni.showToast({ title: e?.message || '上传失败', icon: 'none' })
          await loadQuota()
        } finally {
          uploading.value = false
        }
      },
    })
  })()
}

async function submitHomework() {
  if (!ossKeys.value.length) return
  submitting.value = true
  try {
    const r = await createHomework({
      sourceType: 1,
      title: title.value.trim() || '家庭作业',
      subject: subjects[subjectIndex.value],
      images: ossKeys.value.map((key, i) => ({ ossKey: key, sortOrder: i + 1 })),
    })
    try {
      tagCachedHomework(ossKeys.value, r.homeworkId)
    } catch {
      /* ignore */
    }
    ossKeys.value = []
    previewPaths.value = []
    fileHint.value = ''
    setPendingAnalysis(r.taskId, r.homeworkId)
    await refreshPending()
    await loadQuota()
    uni.navigateTo({
      url: `/pages/progress/index?taskId=${r.taskId}&homeworkId=${r.homeworkId}`,
    })
  } catch (e: unknown) {
    const msg = String((e as { message?: string })?.message || '提交失败')
    const quotaGone = /今日分析次数已用完|已用完/i.test(msg)
    if (isSystemBusyError(e)) {
      uni.showModal({
        title: '暂时无法提交',
        content: formatSystemBusyToast(e),
        confirmText: '去配模型',
        cancelText: '知道了',
        success: (r) => {
          if (r.confirm) uni.navigateTo({ url: '/pages/settings/llm' })
        },
      })
    } else if (quotaGone) {
      uni.showModal({
        title: '今日次数已用完',
        content:
          '平台每日分析次数有限。可在「设置 → AI 模型」配置个人模型（调用云端 API，不是装在手机里），配置后可不限平台次数。',
        confirmText: '去配置',
        cancelText: '取消',
        success: (r) => {
          if (r.confirm) uni.navigateTo({ url: '/pages/settings/llm' })
        },
      })
    } else {
      uni.showToast({ title: msg.slice(0, 40), icon: 'none', duration: 2500 })
    }
    await loadQuota()
  } finally {
    submitting.value = false
  }
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f5f7fb;
  padding-left: 32rpx;
  padding-right: 32rpx;
  padding-bottom: calc(32rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.hello-block {
  margin-bottom: 28rpx;
}
.hello {
  display: block;
  font-size: 44rpx;
  font-weight: 700;
  color: #111827;
  line-height: 1.35;
  word-break: break-all;
}
.sub {
  display: block;
  margin-top: 10rpx;
  font-size: 26rpx;
  color: #8b95a8;
  line-height: 1.55;
  max-width: 92%;
}
.cta {
  height: 96rpx;
  border-radius: 20rpx;
  background: #1677ff;
  border: none;
  margin-bottom: 12rpx;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 14rpx;
  box-shadow: 0 12rpx 28rpx rgba(22, 119, 255, 0.22);
  padding: 0;
}
.cta::after {
  border: none;
}
.quota-hint {
  display: block;
  text-align: center;
  font-size: 24rpx;
  color: #2563eb;
  line-height: 1.45;
  margin: 0 0 24rpx;
}
.cta-icon {
  width: 40rpx;
  height: 40rpx;
}
.cta-text {
  font-size: 32rpx;
  font-weight: 600;
  color: #fff;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  box-shadow: 0 2rpx 16rpx rgba(15, 23, 42, 0.04);
}
.form-card {
  padding: 4rpx 28rpx 8rpx;
  margin-bottom: 24rpx;
}
.form-row {
  display: flex;
  align-items: center;
  min-height: 104rpx;
  border-bottom: 1rpx solid #f0f2f5;
}
.form-row.last {
  border-bottom: none;
}
.flabel {
  width: 168rpx;
  font-size: 28rpx;
  color: #6b7280;
  flex-shrink: 0;
}
.picker-wrap {
  flex: 1;
  min-width: 0;
}
.field-box {
  flex: 1;
  min-width: 0;
  height: 72rpx;
  padding: 0 22rpx;
  box-sizing: border-box;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12rpx;
  background: #f5f7fb;
  border: 1rpx solid #e5e7eb;
  border-radius: 12rpx;
}
.input-box {
  padding-right: 16rpx;
}
.field-val {
  flex: 1;
  font-size: 32rpx;
  font-weight: 500;
  color: #111827;
  line-height: 1.2;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  text-align: left;
}
.field-arrow {
  font-size: 20rpx;
  color: #9ca3af;
  line-height: 1;
  flex-shrink: 0;
}
.field-input {
  flex: 1;
  width: 100%;
  height: 72rpx;
  font-size: 32rpx;
  color: #111827;
  text-align: left;
}
.ph {
  color: #c4c9d4;
  font-size: 28rpx;
  text-align: left;
}
.hint {
  margin: 4rpx 0 16rpx;
  font-size: 24rpx;
  color: #1677ff;
}
.previews {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
  margin-bottom: 16rpx;
}
.thumb {
  width: 112rpx;
  height: 112rpx;
  border-radius: 12rpx;
  background: #eef2f7;
}
.submit {
  margin: 8rpx 0 20rpx;
  height: 80rpx;
  line-height: 80rpx;
  border-radius: 16rpx;
  background: #eff6ff;
  color: #1677ff;
  font-size: 28rpx;
  font-weight: 600;
  border: none;
}
.submit::after {
  border: none;
}
.pending-section {
  margin-bottom: 8rpx;
}
.pending-row {
  display: flex;
  align-items: center;
  padding: 24rpx 28rpx;
  border-bottom: 1rpx solid #eef2f7;
}
.pending-row.last {
  border-bottom: none;
}
.pending-icon-wrap {
  width: 72rpx;
  height: 72rpx;
  border-radius: 50%;
  background: #eff6ff;
  display: flex;
  align-items: center;
  justify-content: center;
  margin-right: 20rpx;
  flex-shrink: 0;
}
.pending-icon {
  width: 36rpx;
  height: 36rpx;
}
.pending-main {
  flex: 1;
  min-width: 0;
}
.pending-title-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12rpx;
}
.pending-title {
  font-size: 30rpx;
  font-weight: 650;
  color: #111827;
}
.pending-pct {
  font-size: 28rpx;
  font-weight: 700;
  color: #1677ff;
  flex-shrink: 0;
}
.pending-meta {
  display: block;
  margin-top: 6rpx;
  font-size: 24rpx;
  color: #8b95a8;
}
.pending-go {
  margin-left: 12rpx;
  font-size: 24rpx;
  color: #1677ff;
  flex-shrink: 0;
}
.pending-bar {
  margin-top: 14rpx;
  height: 10rpx;
  border-radius: 999rpx;
  background: #e8eef8;
  overflow: hidden;
}
.pending-fill {
  height: 100%;
  border-radius: 999rpx;
  background: linear-gradient(90deg, #3b82f6, #1677ff);
  transition: width 0.35s ease;
  min-width: 0;
}
.section {
  margin-top: 8rpx;
  margin-bottom: 8rpx;
}
.fav-section {
  margin-bottom: 20rpx;
}
.section-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin: 0 4rpx 16rpx;
}
.section-title {
  font-size: 30rpx;
  font-weight: 700;
  color: #111827;
}
.more {
  font-size: 26rpx;
  color: #8b95a8;
}
.fav-card {
  padding: 8rpx 8rpx 4rpx;
}
.fav-scroll {
  white-space: nowrap;
  width: 100%;
}
.fav-item {
  display: inline-flex;
  flex-direction: column;
  align-items: center;
  width: 148rpx;
  padding: 20rpx 8rpx 24rpx;
  vertical-align: top;
}
.fav-icon-wrap {
  width: 80rpx;
  height: 80rpx;
  border-radius: 50%;
  background: #eff6ff;
  display: flex;
  align-items: center;
  justify-content: center;
  margin-bottom: 12rpx;
}
.fav-icon {
  width: 40rpx;
  height: 40rpx;
}
.fav-name {
  font-size: 24rpx;
  color: #334155;
  max-width: 132rpx;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  text-align: center;
}
.fav-empty {
  padding: 36rpx 24rpx;
  text-align: center;
}
.fav-empty-text {
  font-size: 24rpx;
  color: #8b95a8;
}
.recent-item {
  display: flex;
  align-items: center;
  padding: 24rpx 24rpx;
  border-bottom: 1rpx solid #f0f2f5;
}
.recent-item:last-child {
  border-bottom: none;
}
.recent-thumb {
  width: 80rpx;
  height: 80rpx;
  border-radius: 14rpx;
  margin-right: 20rpx;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}
.tone-math {
  background: #eff6ff;
}
.tone-cn {
  background: #fff7ed;
}
.tone-en {
  background: #ecfdf5;
}
.tone-phy {
  background: #f5f3ff;
}
.tone-chem {
  background: #ecfeff;
}
.recent-thumb-text {
  font-size: 28rpx;
  font-weight: 700;
  color: #1677ff;
}
.tone-cn .recent-thumb-text {
  color: #ea580c;
}
.tone-en .recent-thumb-text {
  color: #059669;
}
.tone-phy .recent-thumb-text {
  color: #7c3aed;
}
.tone-chem .recent-thumb-text {
  color: #0891b2;
}
.recent-main {
  flex: 1;
  min-width: 0;
}
.recent-title {
  display: block;
  font-size: 28rpx;
  font-weight: 600;
  color: #111827;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.recent-meta {
  display: block;
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #8b95a8;
}
.recent-status {
  font-size: 24rpx;
  color: #8b95a8;
  margin-left: 12rpx;
  flex-shrink: 0;
}
.recent-status.busy {
  color: #1677ff;
}
.recent-status.queue {
  color: #d97706;
}
.recent-status.ok {
  color: #16a34a;
}
.recent-status.fail {
  color: #ef4444;
}
.empty {
  padding: 56rpx 28rpx 52rpx;
  display: flex;
  flex-direction: column;
  align-items: center;
}
.empty-dot {
  width: 64rpx;
  height: 64rpx;
  border-radius: 50%;
  background: #eef2f7;
  margin-bottom: 20rpx;
}
.empty-title {
  font-size: 28rpx;
  color: #6b7280;
  font-weight: 500;
}
.empty-sub {
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #a0a8b8;
}
</style>
