<template>
  <view class="page">
    <view class="header">
      <view class="header-row">
        <view class="header-text">
          <text class="title">{{ studentTitle }}</text>
          <text class="desc">{{ rangeDesc }}</text>
        </view>
        <text class="edit-link" @click="goEdit">编辑档案</text>
      </view>
    </view>

    <scroll-view class="tabs-scroll" scroll-x :show-scrollbar="false">
      <view class="tabs">
        <text
          v-for="(s, si) in subjects"
          :key="'tab-' + si"
          :class="['tab', subject === s ? 'on' : '']"
          :data-si="si"
          @click="onTabClick"
        >{{ s }}</text>
      </view>
    </scroll-view>

    <view class="section">
      <view v-if="loading" class="empty">加载中…</view>
      <template v-else-if="dash">
        <view class="stat-row">
          <view class="stat-box">
            <text class="num">{{ stats.accuracyPercent }}%</text>
            <text class="label">正确率</text>
          </view>
          <view class="stat-box">
            <text class="num">{{ stats.homeworkCount }}</text>
            <text class="label">作业</text>
          </view>
          <view class="stat-box">
            <text class="num danger">{{ stats.wrongCount }}</text>
            <text class="label">错题</text>
          </view>
        </view>

        <text class="section-title">薄弱点</text>
        <view class="card">
          <view v-if="weakDetails.length === 0" class="empty-inline">近 14 天暂无薄弱点，继续保持</view>
          <view v-else class="chip-row">
            <text
              v-for="(wp, wi) in weakDetails"
              :key="'wp-' + wi"
              :class="['chip', levelClass(wp.level)]"
            >{{ wp.name }}</text>
          </view>
        </view>

        <text class="section-title">近期趋势</text>
        <view class="card">
          <view v-if="!hasTrendData" class="empty-inline">暂无完成作业，趋势将在分析后出现</view>
          <view v-else class="trend">
            <canvas
              canvas-id="trendLine"
              id="trendLine"
              class="trend-canvas"
              :style="{ width: canvasCssW + 'px', height: canvasCssH + 'px' }"
            />
            <view class="trend-x">
              <text
                v-for="(p, idx) in trendSparse"
                :key="'tx-' + idx"
                class="trend-lab"
              >{{ trendLabel(idx) }}</text>
            </view>
            <text class="trend-cap">正确率% · 近 14 天有作业的日期</text>
          </view>
        </view>

        <text class="section-title">错因分布</text>
        <view class="card">
          <view v-if="errorShares.length === 0" class="empty-inline">暂无错因数据</view>
          <view v-else>
            <view
              v-for="(e, idx) in errorShares"
              :key="'err-' + idx"
              class="err-row"
              :class="{ last: idx === errorShares.length - 1 }"
            >
              <view class="err-top">
                <text class="err-name">{{ e.name }}</text>
                <text class="err-pct">{{ e.percent }}%</text>
              </view>
              <view class="err-track">
                <view class="err-fill" :style="{ width: e.percent + '%' }" />
              </view>
            </view>
          </view>
        </view>

        <text class="section-title">本段摘要</text>
        <view class="card">
          <text class="summary">{{ stats.summary }}</text>
        </view>

        <text class="section-title">最近动态</text>
        <view class="card">
          <view v-if="activities.length === 0" class="empty-inline">暂无动态</view>
          <view
            v-for="(a, idx) in activities"
            :key="'act-' + idx"
            class="activity"
            :class="{ last: idx === activities.length - 1 }"
            :data-idx="idx"
            @click="onActivityClick"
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
            <view v-if="highlightList(a).length" class="hl-row">
              <text class="hl-label">主要错因</text>
              <text
                v-for="(h, hi) in highlightList(a)"
                :key="'hl-' + idx + '-' + hi"
                class="hl-tag"
              >{{ h }}</text>
            </view>
          </view>
          <view class="more-row" @click="goActivities">
            <text class="more-link">查看全部动态</text>
          </view>
        </view>

        <text class="section-title">快捷跳转</text>
        <view class="card">
          <view class="list-item" @click="goWrongBook">
            <text class="icon">📕</text>
            <view class="content">
              <text class="a-title">错题本</text>
              <text class="meta">查看与复习本段错题</text>
            </view>
            <text class="arrow">›</text>
          </view>
          <view class="list-item last" @click="goTraining">
            <text class="icon">🎯</text>
            <view class="content">
              <text class="a-title">靶向训练</text>
              <text class="meta">未完成 / 已完成记录</text>
            </view>
            <text class="arrow">›</text>
          </view>
        </view>
      </template>
      <view v-else class="empty">暂无学情数据</view>
      <OfficialAccountGuide />
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, getCurrentInstance, nextTick, ref, watch } from 'vue'
import { onReady, onShow } from '@dcloudio/uni-app'
import OfficialAccountGuide from '@/components/OfficialAccountGuide.vue'
import {
  getDashboard,
  type DashboardActivityDto,
  type DashboardResponse,
  type ErrorTypeShareDto,
  type TrendPointDto,
  type WeakPointDto,
} from '@/api/reports'
import { gradeSemesterLabel } from '@/utils/studentProfile'

const subjects = ['全部', '数学', '语文', '英语', '物理', '化学'] as const
const subject = ref<(typeof subjects)[number]>('全部')
const loading = ref(true)
const dash = ref<DashboardResponse | null>(null)

const stats = computed(() => {
  const w = dash.value?.thisWeek
  return {
    accuracyPercent: w?.accuracyPercent ?? 0,
    homeworkCount: w?.homeworkCount ?? 0,
    wrongCount: w?.wrongCount ?? 0,
    summary: w?.summary ?? '',
  }
})
const weakDetails = computed<WeakPointDto[]>(() => {
  const list = dash.value?.thisWeek?.weakPointDetails
  return Array.isArray(list) ? list : []
})
const errorShares = computed<ErrorTypeShareDto[]>(() => {
  const list = dash.value?.thisWeek?.errorTypeShares
  return Array.isArray(list) ? list : []
})
const activities = computed(() => {
  const list = dash.value?.thisWeek?.recentActivities
  return Array.isArray(list) ? list : []
})

/** 趋势图只展示有作业的日期，最多 7 个点 */
const trendSparse = computed<TrendPointDto[]>(() => {
  const all = dash.value?.thisWeek?.accuracyTrend
  if (!Array.isArray(all) || !all.length) return []
  const withData = all.filter((p) => p && p.homeworkCount > 0)
  if (withData.length) return withData.slice(-7)
  return all.slice(-7)
})

const hasTrendData = computed(() => trendSparse.value.some((p) => p.homeworkCount > 0))

const canvasCssW = ref(300)
const canvasCssH = ref(160)
let canvasReady = false
let drawTimer: ReturnType<typeof setTimeout> | null = null

function measureCanvas() {
  try {
    const sys = uni.getSystemInfoSync()
    const side = uni.upx2px(32 + 28) * 2
    canvasCssW.value = Math.max(240, Math.floor(sys.windowWidth - side))
    canvasCssH.value = Math.round(canvasCssW.value * 0.42)
  } catch {
    canvasCssW.value = 300
    canvasCssH.value = 160
  }
}

function scheduleDraw() {
  if (drawTimer) clearTimeout(drawTimer)
  drawTimer = setTimeout(() => {
    drawTimer = null
    drawTrendLine()
  }, 100)
}

function drawTrendLine() {
  const pts = trendSparse.value
  if (!pts.length || !hasTrendData.value || !canvasReady) return

  const W = canvasCssW.value
  const H = canvasCssH.value
  const padL = 28
  const padR = 12
  const padT = 22
  const padB = 10
  const plotW = W - padL - padR
  const plotH = H - padT - padB
  const n = pts.length
  const coords = pts.map((p, i) => {
    const x = n === 1 ? padL + plotW / 2 : padL + (plotW * i) / (n - 1)
    const y = padT + plotH * (1 - Math.max(0, Math.min(100, Number(p.accuracyPercent) || 0)) / 100)
    return { x, y, p }
  })

  try {
    const inst = getCurrentInstance()?.proxy as any
    const ctx = uni.createCanvasContext('trendLine', inst)
    if (!ctx) return

    ctx.clearRect(0, 0, W, H)
    ctx.setFillStyle('#ffffff')
    ctx.fillRect(0, 0, W, H)

    ;[0, 50, 100].forEach((v) => {
      const y = padT + plotH * (1 - v / 100)
      ctx.setStrokeStyle('#E8EEF5')
      ctx.setLineWidth(1)
      ctx.beginPath()
      ctx.moveTo(padL, y)
      ctx.lineTo(W - padR, y)
      ctx.stroke()
      ctx.setFillStyle('#9CA3AF')
      ctx.setFontSize(10)
      ctx.setTextAlign('right')
      ctx.fillText(String(v), padL - 4, y + 3)
    })

    if (coords.length >= 2) {
      ctx.beginPath()
      coords.forEach((c, i) => {
        if (i === 0) ctx.moveTo(c.x, c.y)
        else ctx.lineTo(c.x, c.y)
      })
      ctx.lineTo(coords[coords.length - 1].x, padT + plotH)
      ctx.lineTo(coords[0].x, padT + plotH)
      ctx.closePath()
      ctx.setFillStyle('rgba(22, 119, 255, 0.08)')
      ctx.fill()
    }

    ctx.setStrokeStyle('#1677FF')
    ctx.setLineWidth(2.5)
    ctx.setLineCap('round')
    ctx.setLineJoin('round')
    ctx.beginPath()
    coords.forEach((c, i) => {
      if (i === 0) ctx.moveTo(c.x, c.y)
      else ctx.lineTo(c.x, c.y)
    })
    ctx.stroke()

    coords.forEach((c) => {
      ctx.beginPath()
      ctx.setFillStyle('#ffffff')
      ctx.arc(c.x, c.y, 4.5, 0, Math.PI * 2)
      ctx.fill()
      ctx.beginPath()
      ctx.setFillStyle('#1677FF')
      ctx.arc(c.x, c.y, 3.2, 0, Math.PI * 2)
      ctx.fill()
      ctx.setFillStyle('#1677FF')
      ctx.setFontSize(10)
      ctx.setTextAlign('center')
      ctx.fillText(`${c.p.accuracyPercent}%`, c.x, c.y - 8)
    })

    ctx.draw()
  } catch {
    /* canvas 未就绪时忽略 */
  }
}

watch(
  () => [hasTrendData.value, trendSparse.value.length, canvasCssW.value] as const,
  () => {
    if (hasTrendData.value) scheduleDraw()
  },
)

onReady(() => {
  canvasReady = true
  measureCanvas()
  scheduleDraw()
})

const studentTitle = computed(() => {
  const s = dash.value?.student
  if (!s) return '学情'
  return s.nickName?.trim() || '学情'
})

const rangeDesc = computed(() => {
  const s = dash.value?.student
  const w = dash.value?.thisWeek
  if (!s || !w) return '近 14 天学情'
  const grade = gradeSemesterLabel(s.grade, s.semester)
  const base = grade ? `${grade} · 近 14 天` : '近 14 天学情'
  return `${base} · ${w.weekLabel}`
})

function onTabClick(e: { currentTarget?: { dataset?: { si?: string | number } } }) {
  const si = Number(e?.currentTarget?.dataset?.si)
  if (Number.isNaN(si) || si < 0 || si >= subjects.length) return
  const s = subjects[si]
  if (subject.value === s) return
  subject.value = s
  void load()
}

function trendLabel(idx: number) {
  const list = trendSparse.value
  const p = list[idx]
  if (!p) return ''
  if (list.length <= 4) return p.dateLabel
  if (idx === 0 || idx === list.length - 1 || idx === Math.floor(list.length / 2)) return p.dateLabel
  return ''
}

function highlightList(a: DashboardActivityDto) {
  return Array.isArray(a?.highlights) ? a.highlights.filter(Boolean) : []
}

function levelClass(level: string) {
  if (level === '薄弱') return 'bad'
  if (level === '良好') return 'ok'
  return 'mid'
}

function isInProgress(a: DashboardActivityDto) {
  return a.type === 'training' && a.correctCount == null
}

function hasResult(a: DashboardActivityDto) {
  return !isInProgress(a) && a.totalQuestions != null && a.totalQuestions > 0 && a.correctCount != null
}

function badgeText(a: DashboardActivityDto) {
  if (a.type === 'homework') return a.subject || '作业'
  return isInProgress(a) ? '进行中' : '训练'
}

function badgeClass(a: DashboardActivityDto) {
  if (a.type === 'homework') return 'hw'
  return isInProgress(a) ? 'ing' : 'tr'
}

function onActivityClick(e: { currentTarget?: { dataset?: { idx?: string | number } } }) {
  const idx = Number(e?.currentTarget?.dataset?.idx)
  const a = activities.value[idx]
  if (!a) return
  if (a.type === 'homework' && a.refId) {
    uni.navigateTo({ url: `/pages/result/index?id=${a.refId}` })
    return
  }
  if (a.type === 'training' && a.refId) {
    if (isInProgress(a)) {
      uni.navigateTo({ url: `/pages/training/index?id=${a.refId}` })
      return
    }
    uni.navigateTo({ url: `/pages/training/result?id=${a.refId}` })
  }
}

function goEdit() {
  uni.navigateTo({ url: '/pages/onboarding/index?mode=edit' })
}
function goActivities() {
  uni.navigateTo({ url: '/pages/parent/activities' })
}
function goWrongBook() {
  uni.navigateTo({ url: '/pages/wrong-book/list' })
}
function goTraining() {
  uni.navigateTo({ url: '/pages/training/list' })
}

async function load() {
  loading.value = true
  try {
    dash.value = await getDashboard(subject.value)
    await nextTick()
    measureCanvas()
    scheduleDraw()
  } catch (e: any) {
    dash.value = null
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
  background: #f5f7fb;
  padding-bottom: 48rpx;
}
.header {
  padding: 32rpx 40rpx 8rpx;
}
.header-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16rpx;
}
.header-text {
  flex: 1;
  min-width: 0;
}
.title {
  display: block;
  font-size: 44rpx;
  font-weight: 700;
  color: #111827;
}
.desc {
  display: block;
  margin-top: 8rpx;
  font-size: 26rpx;
  color: #8b95a8;
}
.edit-link {
  flex-shrink: 0;
  margin-top: 8rpx;
  font-size: 26rpx;
  color: #1677ff;
  font-weight: 500;
}
.tabs-scroll {
  width: 100%;
  white-space: nowrap;
}
.tabs {
  display: inline-flex;
  gap: 16rpx;
  padding: 12rpx 32rpx 20rpx;
}
.tab {
  display: inline-block;
  padding: 12rpx 28rpx;
  font-size: 26rpx;
  color: #6b7280;
  background: #fff;
  border: 1rpx solid #e5e7eb;
  border-radius: 999rpx;
}
.tab.on {
  color: #fff;
  background: #1677ff;
  border-color: #1677ff;
  font-weight: 600;
}
.section {
  padding: 0 32rpx;
}
.stat-row {
  display: flex;
  gap: 16rpx;
  margin-bottom: 8rpx;
}
.stat-box {
  flex: 1;
  background: #fff;
  border-radius: 20rpx;
  padding: 28rpx 12rpx;
  text-align: center;
}
.num {
  display: block;
  font-size: 40rpx;
  font-weight: 700;
  color: #1677ff;
  line-height: 1.2;
}
.num.danger {
  color: #ef4444;
}
.label {
  display: block;
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #8b95a8;
}
.section-title {
  display: block;
  margin: 28rpx 0 14rpx;
  font-size: 30rpx;
  font-weight: 600;
  color: #111827;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  padding: 28rpx;
}
.chip-row {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
}
.chip {
  font-size: 24rpx;
  padding: 10rpx 20rpx;
  border-radius: 999rpx;
  background: #f3f4f6;
  color: #4b5563;
}
.chip.bad {
  color: #dc2626;
  background: #fef2f2;
}
.chip.mid {
  color: #d97706;
  background: #fffbeb;
}
.chip.ok {
  color: #16a34a;
  background: #f0fdf4;
}
.trend-canvas {
  width: 100%;
  display: block;
}
.trend-x {
  display: flex;
  justify-content: space-between;
  margin-top: 4rpx;
  padding: 0 8rpx 0 28rpx;
}
.trend-lab {
  flex: 1;
  text-align: center;
  font-size: 20rpx;
  color: #9ca3af;
  min-height: 28rpx;
}
.trend-cap {
  display: block;
  margin-top: 12rpx;
  font-size: 22rpx;
  color: #9ca3af;
  text-align: center;
}
.err-row {
  margin-bottom: 22rpx;
}
.err-row.last {
  margin-bottom: 0;
}
.err-top {
  display: flex;
  justify-content: space-between;
  margin-bottom: 10rpx;
}
.err-name {
  font-size: 26rpx;
  color: #374151;
}
.err-pct {
  font-size: 26rpx;
  color: #1677ff;
  font-weight: 600;
}
.err-track {
  height: 12rpx;
  background: #eef2f7;
  border-radius: 999rpx;
  overflow: hidden;
}
.err-fill {
  height: 100%;
  background: #1677ff;
  border-radius: 999rpx;
  min-width: 4rpx;
}
.summary {
  font-size: 28rpx;
  line-height: 1.8;
  color: #374151;
}
.list-item {
  display: flex;
  align-items: center;
  padding: 16rpx 0;
  border-bottom: 1rpx solid #f1f5f9;
}
.list-item.last {
  border-bottom: none;
  padding-bottom: 0;
}
.activity {
  padding: 24rpx 0;
  border-bottom: 1rpx solid #f1f5f9;
}
.activity.last {
  border-bottom: none;
  padding-bottom: 4rpx;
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
  color: #1677ff;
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
.more-row {
  margin-top: 8rpx;
  padding-top: 24rpx;
  border-top: 1rpx solid #f1f5f9;
  text-align: center;
}
.more-link {
  font-size: 26rpx;
  color: #1677ff;
  font-weight: 500;
}
.content {
  flex: 1;
  min-width: 0;
}
.a-title {
  display: block;
  font-size: 28rpx;
  color: #111827;
  font-weight: 600;
}
.meta {
  display: block;
  margin-top: 6rpx;
  font-size: 24rpx;
  color: #9ca3af;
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
  color: #1677ff;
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
.icon {
  font-size: 36rpx;
  margin-right: 20rpx;
}
.arrow {
  color: #cbd5e1;
  font-size: 36rpx;
  margin-left: 12rpx;
}
.empty,
.empty-inline {
  text-align: center;
  color: #94a3b8;
  font-size: 28rpx;
  padding: 40rpx 0;
}
.empty-inline {
  padding: 16rpx 0;
}
</style>
