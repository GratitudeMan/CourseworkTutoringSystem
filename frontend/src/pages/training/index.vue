<template>
  <view class="page" v-if="plan">
    <view v-if="localFinished" class="done">
      <text class="done-title">训练完成</text>
      <text class="done-score">正确 {{ correctCount }} / {{ plan.questionCount }}</text>
      <text class="done-desc">{{ plan.title }}</text>

      <view v-if="finishSummary" class="summary-box">
        <view class="summary-head">
          <text :class="['level-tag', finishSummary.level]">{{ finishSummary.levelText }}</text>
          <text class="level-acc">正确率 {{ finishAccuracy }}%</text>
        </view>
        <text class="summary-p">{{ finishSummary.paragraph }}</text>
        <view v-if="(finishSummary.weakTypes || []).length" class="weak-row">
          <text class="weak-label">靶向错因</text>
          <text v-for="t in finishSummary.weakTypes || []" :key="t" class="weak-tag">{{ t }}</text>
        </view>
        <view class="tips">
          <text v-for="(tip, i) in finishSummary.tips || []" :key="i" class="tip-line">{{ i + 1 }}. {{ tip }}</text>
        </view>
      </view>

      <button class="btn primary" @click="goResultDetail">查看结果详情</button>
      <button class="btn outline" @click="goHome">回首页</button>
      <button class="btn outline" @click="goWrong">去错题本</button>
      <button
        v-if="lastWrongItemId"
        class="btn outline"
        style="margin-top: 16rpx"
        @click="askAiFor(lastWrongItemId)"
      >错题问 AI 老师</button>
    </view>

    <view v-else-if="current" class="quiz">
      <view class="top">
        <text class="tag">{{ current.questionTypeName }}</text>
        <text class="progress-text">{{ index + 1 }} / {{ plan.questionCount }}</text>
      </view>
      <view class="bar"><view class="fill" :style="{ width: progressPct + '%' }" /></view>
      <text class="draft-hint">已作答 {{ draftedCount }} / {{ plan.questionCount }} · 全部完成后统一提交</text>

      <view class="card">
        <text class="qno">第 {{ current.sortOrder }} 题</text>
        <MathText class="stem" :text="displayStem" />
        <view v-if="current?.cropImageUrl" class="diagram-card" @click="previewDiagram">
          <CachedImage
            img-class="diagram"
            miss-class="diagram-miss"
            :src="current.cropImageUrl"
            mode="widthFix"
            show-miss
            miss-text="示意图加载失败，点击重试"
            @error="onDiagramError"
          />
          <text class="diagram-hint">点击可放大查看示意图</text>
        </view>

        <view v-if="current.options?.length" class="options">
          <view
            v-for="opt in current.options"
            :key="opt.key"
            class="option"
            :class="optionClass(opt.key)"
            @click="pickDraft(opt.key)"
          >
            <text class="opt-key">{{ opt.key }}.</text>
            <MathText class="opt-text" :text="opt.text" />
          </view>
        </view>

        <view v-else-if="isPhotoQuestion" class="photo-box">
          <text class="photo-tip">请在纸上写出完整解题步骤，拍照上传（最多 3 张）</text>
          <view class="photo-grid">
            <view v-for="(p, pi) in draftPhotos" :key="pi" class="photo-item">
              <image class="photo-img" :src="p.path" mode="aspectFill" @click="previewPhoto(pi)" />
              <text class="photo-del" @click="removePhoto(pi)">删除</text>
            </view>
            <view v-if="draftPhotos.length < 3" class="photo-add" @click="addPhoto">
              <text class="photo-add-icon">+</text>
              <text class="photo-add-text">拍照/相册</text>
            </view>
          </view>
        </view>

        <view v-else class="text-answer">
          <text class="photo-tip">
            {{
              insertSymbols.length
                ? '请填写答案；图形符号可点下方按钮插入（多个空用顿号或逗号分隔）'
                : '请填写答案'
            }}
          </text>
          <input
            class="answer-input"
            :value="draftText"
            :placeholder="insertSymbols.length ? '如：3、△、★' : '输入答案'"
            @input="onTextInput"
          />
          <view v-if="insertSymbols.length" class="symbol-bar">
            <text class="symbol-label">插入符号</text>
            <view class="symbol-chips">
              <view
                v-for="sym in insertSymbols"
                :key="sym"
                class="symbol-chip"
                @click="insertSymbol(sym)"
              >{{ sym }}</view>
              <view class="symbol-chip muted" @click="insertSymbol('、')">顿号</view>
              <view class="symbol-chip muted" @click="insertSymbol('和')">和</view>
            </view>
          </view>
        </view>
      </view>

      <view class="nav-row">
        <button class="btn outline nav-btn" :disabled="index <= 0" @click="goPrev">上一题</button>
        <button class="btn outline nav-btn" :disabled="isLast" @click="goNext">下一题</button>
      </view>

      <button
        class="btn primary"
        :disabled="!allDrafted || submitting"
        @click="submitAll"
      >
        {{ submitting ? '正在判分…' : '全部完成，提交判分' }}
      </button>
      <view class="ask-link" @click="askAi">这题不会？问 AI 老师</view>
      <view class="later" @click="goHome">稍后再做</view>
    </view>
  </view>
  <view v-else class="page loading"><text>{{ loadingText }}</text></view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import MathText from '@/components/MathText.vue'
import {
  batchSubmitTrainingPlan,
  enqueueVariantPrep,
  generateTrainingPlan,
  getTrainingPlan,
  getVariantPrepStatus,
  type TrainingPlan,
} from '@/api/training'
import { uploadHomeworkFile } from '@/api/homework'
import { putImageFromLocalFile, removeCachedImage } from '@/utils/imageCache'
import { loadMediaForDisplay } from '@/utils/loadMedia'
import { goHomeTab } from '@/utils/nav'
import { buildTrainingSummary } from '@/utils/trainingSummary'
import { extractInsertSymbols } from '@/utils/mathDisplay'
import CachedImage from '@/components/CachedImage.vue'

type Draft = { answer?: string; imageKeys?: string[]; localPaths?: string[] }

const plan = ref<TrainingPlan | null>(null)
const index = ref(0)
const submitting = ref(false)
const loadingText = ref('准备训练…')
const drafts = ref<Record<number, Draft>>({})
const localFinished = ref(false)

const items = computed(() => plan.value?.items ?? [])
const current = computed(() => items.value[index.value] || null)

const progressPct = computed(() => {
  if (!plan.value?.questionCount) return 0
  return Math.round((draftedCount.value / plan.value.questionCount) * 100)
})

const isLast = computed(() => index.value >= items.value.length - 1)
const correctCount = computed(() => items.value.filter((i) => i.isCorrect).length)
const lastWrongItemId = computed(() => {
  const wrongs = items.value.filter((i) => i.answered && i.isCorrect === false)
  return wrongs.length ? wrongs[wrongs.length - 1].itemId : 0
})
const finishSummary = computed(() => (plan.value ? buildTrainingSummary(plan.value) : null))
const finishAccuracy = computed(() => {
  const n = plan.value?.questionCount ?? 0
  if (!n) return 0
  return Math.round((correctCount.value * 100) / n)
})

const displayStem = computed(() => {
  let stem = (current.value?.stem || '').replace(/^\[SEED\]/, '')
  if ((current.value?.cropImageUrl || '').trim()) {
    const idx = stem.indexOf('\n【图形】')
    if (idx >= 0) stem = stem.slice(0, idx).trim()
    else if (stem.startsWith('【图形】')) stem = '如图，请看示意图。'
  }
  return stem
})

const insertSymbols = computed(() => {
  try {
    return extractInsertSymbols(displayStem.value) || []
  } catch {
    return []
  }
})

function onDiagramError() {
  removeCachedImage(current.value?.cropImageUrl)
}

function dataUrlToTempFile(dataUrl: string): Promise<string> {
  return new Promise((resolve, reject) => {
    const m = /^data:image\/([\w+.-]+);base64,(.+)$/i.exec(dataUrl)
    if (!m) {
      reject(new Error('unsupported data url'))
      return
    }
    let ext = (m[1] || 'png').toLowerCase()
    if (ext === 'jpeg') ext = 'jpg'
    const base64 = m[2]
    const fs = uni.getFileSystemManager()
    const root = (globalThis as { wx?: { env?: { USER_DATA_PATH?: string } } }).wx?.env?.USER_DATA_PATH
    if (!root) {
      reject(new Error('no USER_DATA_PATH'))
      return
    }
    const filePath = `${root}/preview_${Date.now()}.${ext}`
    fs.writeFile({
      filePath,
      data: base64,
      encoding: 'base64',
      success: () => resolve(filePath),
      fail: (err) => reject(err),
    })
  })
}

async function previewDiagram() {
  const path = (current.value?.cropImageUrl || '').trim()
  if (!path) {
    uni.showToast({ title: '暂无示意图', icon: 'none' })
    return
  }
  try {
    let local = await loadMediaForDisplay(path)
    if (!local) {
      uni.showToast({ title: '示意图加载失败', icon: 'none' })
      return
    }
    if (local.startsWith('data:')) {
      local = await dataUrlToTempFile(local)
    }
    uni.previewImage({
      urls: [local],
      current: local,
      fail: () => uni.showToast({ title: '无法打开示意图', icon: 'none' }),
    })
  } catch {
    uni.showToast({ title: '无法打开示意图', icon: 'none' })
  }
}

const isPhotoQuestion = computed(() => {
  const c = current.value
  if (!c) return false
  if (c.requiresPhoto) return true
  return c.questionType === 4 && !(c.options && c.options.length)
})

const currentDraft = computed(() => {
  const id = current.value?.itemId
  if (!id) return {} as Draft
  return drafts.value[id] || {}
})

const draftText = computed(() => currentDraft.value.answer || '')
const draftPhotos = computed(() => {
  const keys = currentDraft.value.imageKeys || []
  const paths = currentDraft.value.localPaths || []
  return keys.map((k, i) => ({ key: k, path: paths[i] || '' })).filter((x) => x.path)
})

function isItemDrafted(item: { itemId: number; questionType: number; options?: { key: string }[] | null; requiresPhoto?: boolean; answered?: boolean }) {
  if (item.answered) return true
  const d = drafts.value[item.itemId]
  if (!d) return false
  const photo = item.requiresPhoto || (item.questionType === 4 && !(item.options && item.options.length))
  if (photo) return (d.imageKeys?.length || 0) > 0
  return !!(d.answer && d.answer.trim())
}

const draftedCount = computed(() => items.value.filter((i) => isItemDrafted(i)).length)
const allDrafted = computed(() => items.value.length > 0 && items.value.every((i) => isItemDrafted(i)))

function ensureDraft(itemId: number): Draft {
  if (!drafts.value[itemId]) drafts.value[itemId] = {}
  return drafts.value[itemId]
}

function optionClass(key: string) {
  return currentDraft.value.answer === key ? 'selected' : ''
}

function pickDraft(key: string) {
  if (!current.value || current.value.answered || submitting.value) return
  const d = ensureDraft(current.value.itemId)
  d.answer = key
  drafts.value = { ...drafts.value }
}

function onTextInput(e: any) {
  if (!current.value) return
  const d = ensureDraft(current.value.itemId)
  d.answer = String(e?.detail?.value ?? '')
  drafts.value = { ...drafts.value }
}

function insertSymbol(sym: string) {
  if (!current.value || current.value.answered || submitting.value) return
  const d = ensureDraft(current.value.itemId)
  d.answer = `${d.answer || ''}${sym}`
  drafts.value = { ...drafts.value }
}

function goPrev() {
  if (index.value <= 0) return
  index.value -= 1
}

function goNext() {
  if (isLast.value) return
  index.value += 1
}

async function addPhoto() {
  if (!current.value || submitting.value) return
  const remain = 3 - (currentDraft.value.imageKeys?.length || 0)
  if (remain <= 0) return

  uni.chooseImage({
    count: remain,
    sizeType: ['compressed'],
    sourceType: ['camera', 'album'],
    success: async (res) => {
      const paths = res.tempFilePaths || []
      uni.showLoading({ title: '上传中…', mask: true })
      try {
        const d = ensureDraft(current.value!.itemId)
        d.imageKeys = d.imageKeys || []
        d.localPaths = d.localPaths || []
        for (const p of paths) {
          if (d.imageKeys.length >= 3) break
          const up = await uploadHomeworkFile(p)
          d.imageKeys.push(up.ossKey)
          d.localPaths.push(p)
          try {
            await putImageFromLocalFile(up.ossKey, p)
          } catch {
            /* ignore */
          }
        }
        drafts.value = { ...drafts.value }
      } catch (e: any) {
        uni.showToast({ title: e?.message || '上传失败', icon: 'none' })
      } finally {
        uni.hideLoading()
      }
    },
  })
}

function removePhoto(pi: number) {
  if (!current.value) return
  const d = ensureDraft(current.value.itemId)
  d.imageKeys?.splice(pi, 1)
  d.localPaths?.splice(pi, 1)
  drafts.value = { ...drafts.value }
}

function previewPhoto(pi: number) {
  const urls = draftPhotos.value.map((p) => p.path).filter(Boolean)
  if (!urls.length) return
  uni.previewImage({ urls, current: urls[pi] })
}

async function submitAll() {
  if (!plan.value || !allDrafted.value || submitting.value) return
  submitting.value = true
  loadingText.value = '正在整卷判分…'
  try {
    const answers = items.value.map((it) => {
      const d = drafts.value[it.itemId] || {}
      return {
        itemId: it.itemId,
        answer: d.answer,
        imageKeys: d.imageKeys,
      }
    })
    plan.value = await batchSubmitTrainingPlan(plan.value.id, answers)
    localFinished.value = true
  } catch (e: any) {
    uni.showToast({ title: e?.message || '提交失败', icon: 'none' })
  } finally {
    submitting.value = false
  }
}

function goHome() {
  goHomeTab()
}
function goWrong() {
  uni.navigateTo({ url: '/pages/wrong-book/list' })
}
function goResultDetail() {
  if (!plan.value?.id) return
  uni.redirectTo({ url: `/pages/training/result?id=${plan.value.id}` })
}

function askAi() {
  askAiFor(current.value?.itemId || 0)
}

function askAiFor(itemId: number) {
  if (!itemId) {
    uni.showToast({ title: '当前没有题目', icon: 'none' })
    return
  }
  uni.navigateTo({ url: `/pages/chat/index?trainingItemId=${itemId}` })
}

async function waitVariantPrep(homeworkId: number) {
  loadingText.value = '正在准备变式题…'
  try {
    await enqueueVariantPrep(homeworkId)
  } catch {
    // ignore
  }

  const started = Date.now()
  const maxMs = 120_000
  while (Date.now() - started < maxMs) {
    try {
      const st = await getVariantPrepStatus(homeworkId)
      const pct = Math.max(0, Math.min(100, st.progress ?? 0))
      const stageHint =
        st.stage === 'llm'
          ? 'AI 生成中'
          : st.stage === 'cache_or_local'
            ? '本地/缓存匹配'
            : st.stage === 'resolving'
              ? '匹配错因'
              : st.status === 'queued'
                ? '排队中'
                : '准备中'
      loadingText.value =
        st.neededCount > 0
          ? `${stageHint} ${st.readyCount}/${st.neededCount}（${pct}%）`
          : `${stageHint}（${pct}%）`

      if (st.ready || st.status === 'done') return
      if (st.status === 'failed') {
        loadingText.value = st.errorMessage || '预生成未完成，改用即时组卷…'
        return
      }
    } catch {
      // ignore
    }
    await new Promise((r) => setTimeout(r, 1500))
  }
  loadingText.value = '准备超时，改用即时组卷…'
}

onLoad(async (q) => {
  const planId = Number(q?.id || 0)
  const homeworkId = Number(q?.homeworkId || 0)
  const forceNew = q?.forceNew === '1' || q?.forceNew === 'true'
  const fromWrongs = q?.fromWrongs === '1' || q?.fromWrongs === 'true'
  const types = String(q?.types || '')
    .split(',')
    .map((x) => Number(x))
    .filter((n) => n >= 1 && n <= 4)
  try {
    if (planId) {
      plan.value = await getTrainingPlan(planId)
    } else if (homeworkId) {
      if (fromWrongs) {
        await waitVariantPrep(homeworkId)
        loadingText.value = '正在组训练包…'
      } else {
        loadingText.value = '正在出题…'
      }
      plan.value = await generateTrainingPlan(homeworkId, {
        fromWrongs,
        questionTypes: fromWrongs ? undefined : types.length ? types : [1, 2, 3, 4],
        forceNew: forceNew || fromWrongs || types.length > 0,
      })
    } else {
      loadingText.value = '缺少作业参数'
      return
    }

    if (plan.value?.status === 2 || items.value.every((i) => i.answered)) {
      localFinished.value = true
    } else {
      const first = items.value.findIndex((i) => !i.answered)
      index.value = first >= 0 ? first : 0
    }
    uni.setNavigationBarTitle({ title: plan.value?.title || '靶向训练' })
  } catch (e: any) {
    loadingText.value = e?.message || '加载失败'
    uni.showToast({ title: loadingText.value, icon: 'none' })
  }
})
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding: 24rpx 32rpx 80rpx;
}
.loading {
  text-align: center;
  padding: 120rpx 40rpx;
  color: #64748b;
}
.top {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 16rpx;
}
.tag {
  background: #dbeafe;
  color: #2563eb;
  font-size: 22rpx;
  padding: 6rpx 16rpx;
  border-radius: 8rpx;
}
.progress-text {
  font-size: 26rpx;
  color: #64748b;
}
.bar {
  height: 12rpx;
  background: #e2e8f0;
  border-radius: 999rpx;
  overflow: hidden;
  margin-bottom: 12rpx;
}
.fill {
  height: 100%;
  background: #2563eb;
}
.draft-hint {
  display: block;
  font-size: 22rpx;
  color: #94a3b8;
  margin-bottom: 20rpx;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  padding: 28rpx;
  box-shadow: 0 2rpx 8rpx rgba(0, 0, 0, 0.04);
}
.qno {
  display: block;
  font-size: 24rpx;
  color: #64748b;
  margin-bottom: 12rpx;
}
.stem {
  display: block;
  font-size: 32rpx;
  font-weight: 600;
  color: #1e293b;
  margin-bottom: 24rpx;
}
.diagram-card {
  margin-bottom: 24rpx;
  padding: 16rpx;
  background: #f8fafc;
  border-radius: 16rpx;
  border: 2rpx solid #e2e8f0;
}
:deep(.diagram) {
  width: 100%;
  display: block;
  border-radius: 12rpx;
  background: #fff;
}
:deep(.diagram-miss) {
  min-height: 160rpx;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 28rpx;
  background: #fff;
  border-radius: 12rpx;
  border: 2rpx dashed #cbd5e1;
}
.diagram-hint {
  display: block;
  margin-top: 10rpx;
  font-size: 22rpx;
  color: #94a3b8;
  text-align: center;
}
.options {
  display: flex;
  flex-direction: column;
  gap: 16rpx;
}
.option {
  display: flex;
  align-items: baseline;
  gap: 12rpx;
  padding: 24rpx 28rpx;
  border-radius: 16rpx;
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
}
.option.selected {
  border-color: #2563eb;
  background: #eff6ff;
}
.opt-key {
  font-weight: 700;
  color: #64748b;
}
.opt-text {
  flex: 1;
  font-size: 30rpx;
  color: #1e293b;
}
.photo-tip {
  display: block;
  font-size: 26rpx;
  color: #64748b;
  margin-bottom: 16rpx;
  line-height: 1.5;
}
.photo-grid {
  display: flex;
  flex-wrap: wrap;
  gap: 16rpx;
}
.photo-item,
.photo-add {
  width: 200rpx;
  height: 200rpx;
  border-radius: 16rpx;
  overflow: hidden;
  position: relative;
  background: #f1f5f9;
}
.photo-img {
  width: 100%;
  height: 100%;
}
.photo-del {
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  text-align: center;
  font-size: 22rpx;
  color: #fff;
  background: rgba(15, 23, 42, 0.55);
  padding: 6rpx 0;
}
.photo-add {
  border: 2rpx dashed #cbd5e1;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
}
.photo-add-icon {
  font-size: 48rpx;
  color: #94a3b8;
  line-height: 1;
}
.photo-add-text {
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #94a3b8;
}
.answer-input {
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
  border-radius: 16rpx;
  padding: 20rpx 24rpx;
  font-size: 30rpx;
}
.symbol-bar {
  margin-top: 20rpx;
}
.symbol-label {
  display: block;
  font-size: 22rpx;
  color: #94a3b8;
  margin-bottom: 12rpx;
}
.symbol-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
}
.symbol-chip {
  min-width: 72rpx;
  padding: 12rpx 20rpx;
  text-align: center;
  font-size: 32rpx;
  color: #1e293b;
  background: #eff6ff;
  border: 2rpx solid #bfdbfe;
  border-radius: 12rpx;
}
.symbol-chip.muted {
  font-size: 24rpx;
  color: #475569;
  background: #f8fafc;
  border-color: #e2e8f0;
}
.nav-row {
  display: flex;
  gap: 16rpx;
  margin-top: 28rpx;
}
.nav-btn {
  flex: 1;
  margin-top: 0;
}
.btn {
  margin-top: 28rpx;
  border-radius: 24rpx;
  font-weight: 600;
  font-size: 30rpx;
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
.btn[disabled] {
  opacity: 0.45;
}
.ask-link {
  text-align: center;
  margin-top: 20rpx;
  font-size: 26rpx;
  color: #2563eb;
}
.later {
  text-align: center;
  margin-top: 24rpx;
  font-size: 26rpx;
  color: #94a3b8;
}
.done {
  padding-top: 80rpx;
  text-align: center;
}
.done-title {
  display: block;
  font-size: 44rpx;
  font-weight: 700;
}
.done-score {
  display: block;
  margin-top: 20rpx;
  font-size: 36rpx;
  color: #2563eb;
  font-weight: 700;
}
.done-desc {
  display: block;
  margin: 16rpx 0 28rpx;
  color: #64748b;
  font-size: 26rpx;
}
.summary-box {
  text-align: left;
  background: #fff;
  border-radius: 20rpx;
  padding: 28rpx;
  margin-bottom: 36rpx;
  box-shadow: 0 2rpx 12rpx rgba(15, 23, 42, 0.04);
}
.summary-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 14rpx;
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
  color: #334155;
  line-height: 1.6;
  margin-bottom: 16rpx;
}
.weak-row {
  display: flex;
  flex-wrap: wrap;
  gap: 12rpx;
  align-items: center;
  margin-bottom: 12rpx;
}
.weak-label {
  font-size: 24rpx;
  color: #64748b;
}
.weak-tag {
  font-size: 22rpx;
  color: #b45309;
  background: #fffbeb;
  padding: 4rpx 12rpx;
  border-radius: 8rpx;
}
.tips {
  margin-top: 8rpx;
}
.tip-line {
  display: block;
  font-size: 24rpx;
  color: #64748b;
  line-height: 1.6;
  margin-top: 6rpx;
}
</style>
