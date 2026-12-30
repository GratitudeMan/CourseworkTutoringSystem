<template>
  <view class="page">
    <view class="banner">
      <text class="banner-title">个人大模型设置</text>
      <text class="banner-desc">
        个人模型不是装在手机里，而是把云端 API Key 配给本服务：分析时由服务器调用你选的供应商（如
        DeepSeek）。需选支持识图的型号才能拍作业。启用后不限平台次数，且不会回退到平台通道；未启用则走平台（每日限次）。
      </text>
    </view>

    <text class="section-label">连接参数</text>
    <view class="card form">
      <view class="field">
        <text class="flabel">供应商</text>
        <view class="finput picker" @click="openSheet('provider')">
          <text class="picker-val">{{ currentProvider?.name || '请选择供应商' }}</text>
          <text class="picker-arrow">›</text>
        </view>
        <text v-if="currentProvider?.hint" class="tip">{{ currentProvider.hint }}</text>
        <view v-if="currentProvider" class="cap-box">
          <view class="cap-badge" :class="currentProvider.supportsVision ? 'ok' : 'warn'">
            {{ currentProvider.supportsVision ? '支持识图（可拍作业）' : '仅纯文本（不能拍作业）' }}
          </view>
          <view v-if="currentProvider.canDo?.length" class="cap-block">
            <text class="cap-title can">能做什么</text>
            <text v-for="(line, i) in currentProvider.canDo" :key="'can-' + i" class="cap-line">· {{ line }}</text>
          </view>
          <view v-if="currentProvider.cannotDo?.length" class="cap-block">
            <text class="cap-title cannot">不能 / 需注意</text>
            <text
              v-for="(line, i) in currentProvider.cannotDo"
              :key="'no-' + i"
              class="cap-line warn-line"
            >· {{ line }}</text>
          </view>
        </view>
      </view>

      <view class="field">
        <text class="flabel">模型</text>
        <view v-if="!modelCustom" class="finput picker" @click="openSheet('model')">
          <text class="picker-val">{{ model || '请选择模型' }}</text>
          <text class="picker-arrow">›</text>
        </view>
        <input
          v-else
          v-model="model"
          class="finput"
          placeholder="输入模型名或接入点 ID"
        />
        <text class="link-toggle" @click="toggleModelCustom">{{
          modelCustom ? '改回下拉选择' : '手动输入模型名'
        }}</text>
      </view>

      <view class="field">
        <text class="flabel">Base URL</text>
        <view v-if="!baseUrlCustom" class="finput picker" @click="openSheet('baseUrl')">
          <text class="picker-val">{{ baseUrlDisplay }}</text>
          <text class="picker-arrow">›</text>
        </view>
        <input
          v-else
          v-model="baseUrl"
          class="finput"
          placeholder="https://api.example.com/v1"
        />
        <text class="link-toggle" @click="toggleBaseUrlCustom">{{
          baseUrlCustom ? '改回下拉选择' : '手动输入地址'
        }}</text>
      </view>

      <view class="field">
        <text class="flabel">API Key</text>
        <input
          v-model="apiKey"
          class="finput"
          password
          :placeholder="hasApiKey ? '已保存，留空表示不更换' : '粘贴你的 API Key'"
        />
        <text v-if="hasApiKey" class="tip">{{ apiKeyMasked }}</text>
      </view>
      <view class="switch-row">
        <text class="title">启用个人模型</text>
        <switch
          :key="'llm-en-' + (enabled ? '1' : '0')"
          :checked="enabled"
          color="#2563eb"
          @change="onEnableChange"
        />
      </view>
      <text class="route">{{ routeHint }}</text>
    </view>

    <button class="btn primary" :disabled="busy" @click="onTest">测试连通</button>
    <button class="btn primary solid" :disabled="busy" @click="onSave">保存</button>
    <button class="btn ghost" @click="onClear">仅走平台，限 3 次</button>

    <text v-if="testMsg" :class="['test-msg', testOk ? 'ok' : 'bad']">{{ testMsg }}</text>

    <view v-if="sheetOpen" class="sheet-mask" @click="closeSheet">
      <view class="sheet" @click.stop>
        <view class="sheet-hd">
          <text class="sheet-title">{{ sheetTitle }}</text>
          <text class="sheet-close" @click="closeSheet">关闭</text>
        </view>
        <scroll-view scroll-y class="sheet-body">
          <view
            v-for="(opt, idx) in sheetOptions"
            :key="sheetKind + '-' + idx + '-' + opt"
            :class="['sheet-item', opt === sheetSelected ? 'on' : '']"
            @click="pickSheet(opt)"
          >
            <text class="sheet-item-text">{{ opt }}</text>
            <text v-if="opt === sheetSelected" class="sheet-check">✓</text>
          </view>
          <view v-if="!sheetOptions.length" class="sheet-empty">暂无可选项</view>
        </scroll-view>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import {
  deleteLlmSettings,
  fetchLlmProviders,
  fetchLlmSettings,
  saveLlmSettings,
  testLlmSettings,
  type LlmProviderInfo,
} from '@/api/llmSettings'

const CUSTOM_MARK = '自定义…'

type SheetKind = 'provider' | 'model' | 'baseUrl'

const providers = ref<LlmProviderInfo[]>([])
const provider = ref('deepseek')
const model = ref('deepseek-chat')
const baseUrl = ref('')
const apiKey = ref('')
const enabled = ref(false)
const hasApiKey = ref(false)
const apiKeyMasked = ref('')
const routeHint = ref('未配置时，问 AI 使用平台')
const busy = ref(false)
const testMsg = ref('')
const testOk = ref(false)
const modelCustom = ref(false)
const baseUrlCustom = ref(false)

const sheetOpen = ref(false)
const sheetKind = ref<SheetKind>('provider')
const sheetOptions = ref<string[]>([])
const sheetSelected = ref('')

const currentProvider = computed(() =>
  providers.value.find((x) => x.id === provider.value) || null,
)

const baseUrlDisplay = computed(() => baseUrl.value || '请选择接口地址')

const sheetTitle = computed(() => {
  if (sheetKind.value === 'provider') return '选择供应商'
  if (sheetKind.value === 'model') return '选择模型'
  return '选择 Base URL'
})

function modelListOf(p: LlmProviderInfo | null | undefined): string[] {
  const list = [...(p?.models || [])]
  if (!list.length && p?.defaultModel) list.push(p.defaultModel)
  return list
}

function baseUrlListOf(p: LlmProviderInfo | null | undefined): string[] {
  const list = [...(p?.baseUrls || [])]
  if (!list.length && p?.defaultBaseUrl) list.push(p.defaultBaseUrl)
  return list
}

onShow(async () => {
  try {
    providers.value = await fetchLlmProviders()
  } catch {
    providers.value = []
  }
  try {
    const s = await fetchLlmSettings()
    if (s) {
      provider.value = s.provider
      applyLoadedValues(s.model, s.baseUrl || '')
      enabled.value = s.enabled
      hasApiKey.value = s.hasApiKey
      apiKeyMasked.value = s.apiKeyMasked
      routeHint.value = s.effectiveRouteHint
      apiKey.value = ''
    } else if (providers.value.length) {
      selectProvider(providers.value.find((p) => p.id === 'deepseek') || providers.value[0])
      enabled.value = false
    } else {
      enabled.value = false
    }
  } catch {
    /* ignore */
  }
})

function applyLoadedValues(loadedModel: string, loadedBaseUrl: string) {
  const p = providers.value.find((x) => x.id === provider.value)
  const models = modelListOf(p)
  const urls = baseUrlListOf(p)

  if (loadedModel && models.includes(loadedModel)) {
    model.value = loadedModel
    modelCustom.value = false
  } else if (loadedModel) {
    model.value = loadedModel
    modelCustom.value = true
  } else {
    model.value = p?.defaultModel || ''
    modelCustom.value = false
  }

  if (loadedBaseUrl && urls.includes(loadedBaseUrl)) {
    baseUrl.value = loadedBaseUrl
    baseUrlCustom.value = false
  } else if (loadedBaseUrl) {
    baseUrl.value = loadedBaseUrl
    baseUrlCustom.value = true
  } else {
    baseUrl.value = p?.defaultBaseUrl || (urls[0] && urls[0] !== CUSTOM_MARK ? urls[0] : '')
    baseUrlCustom.value = provider.value === 'custom' && !baseUrl.value
  }
}

function selectProvider(p: LlmProviderInfo) {
  provider.value = p.id
  modelCustom.value = false
  baseUrlCustom.value = false
  model.value = p.defaultModel || p.models?.[0] || ''
  const firstUrl = p.baseUrls?.find((u) => u !== CUSTOM_MARK) || p.defaultBaseUrl || ''
  baseUrl.value = firstUrl
  if (p.id === 'custom' && (!firstUrl || firstUrl === CUSTOM_MARK)) {
    baseUrlCustom.value = true
    baseUrl.value = ''
  }
  if (p.id === 'doubao' && model.value.startsWith('ep-')) {
    modelCustom.value = true
  }
}

function openSheet(kind: SheetKind) {
  sheetKind.value = kind
  if (kind === 'provider') {
    sheetOptions.value = providers.value.map((p) => p.name).filter(Boolean)
    sheetSelected.value = currentProvider.value?.name || ''
  } else if (kind === 'model') {
    sheetOptions.value = modelListOf(currentProvider.value)
    sheetSelected.value = model.value
  } else {
    sheetOptions.value = baseUrlListOf(currentProvider.value)
    sheetSelected.value = baseUrl.value
  }
  if (!sheetOptions.value.length) {
    uni.showToast({ title: '暂无可选项，请稍后重试', icon: 'none' })
    return
  }
  sheetOpen.value = true
}

function closeSheet() {
  sheetOpen.value = false
}

function pickSheet(opt: string) {
  const kind = sheetKind.value
  closeSheet()
  if (kind === 'provider') {
    const p = providers.value.find((x) => x.name === opt)
    if (p) selectProvider(p)
    return
  }
  if (kind === 'model') {
    if (opt === CUSTOM_MARK) {
      modelCustom.value = true
      if (modelListOf(currentProvider.value).includes(model.value)) model.value = ''
      return
    }
    modelCustom.value = false
    model.value = opt
    return
  }
  if (opt === CUSTOM_MARK) {
    baseUrlCustom.value = true
    if (baseUrlListOf(currentProvider.value).includes(baseUrl.value)) baseUrl.value = ''
    return
  }
  baseUrlCustom.value = false
  baseUrl.value = opt
}

function toggleModelCustom() {
  modelCustom.value = !modelCustom.value
  if (!modelCustom.value) {
    const p = currentProvider.value
    const list = modelListOf(p)
    if (p && !list.includes(model.value)) model.value = p.defaultModel || list[0] || ''
  }
}

function toggleBaseUrlCustom() {
  baseUrlCustom.value = !baseUrlCustom.value
  if (!baseUrlCustom.value) {
    const p = currentProvider.value
    const list = baseUrlListOf(p)
    const first = list.find((u) => u !== CUSTOM_MARK) || p?.defaultBaseUrl || ''
    if (p && !list.includes(baseUrl.value)) baseUrl.value = first
  }
}

function onEnableChange(e: { detail?: { value?: boolean | string | number } }) {
  const v = e?.detail?.value
  enabled.value = v === true || v === 'true' || v === 1 || v === '1'
}

async function onSave() {
  if (!provider.value || !model.value.trim()) {
    uni.showToast({ title: '请选择模型', icon: 'none' })
    return
  }
  if (provider.value === 'custom' && !baseUrl.value.trim()) {
    uni.showToast({ title: '请填写 Base URL', icon: 'none' })
    return
  }
  if (enabled.value && !hasApiKey.value && !apiKey.value.trim()) {
    uni.showToast({ title: '启用个人模型时请填写 API Key', icon: 'none' })
    return
  }

  busy.value = true
  testMsg.value = ''
  try {
    const s = await saveLlmSettings({
      provider: provider.value,
      baseUrl: baseUrl.value.trim() || null,
      model: model.value.trim(),
      apiKey: apiKey.value.trim() || null,
      enabled: enabled.value,
    })
    hasApiKey.value = s.hasApiKey
    apiKeyMasked.value = s.apiKeyMasked
    routeHint.value = s.effectiveRouteHint
    enabled.value = s.enabled
    apiKey.value = ''
    uni.showToast({
      title: s.enabled ? '已保存' : '已关闭个人模型，问 AI 走平台',
      icon: 'success',
    })
  } catch (e: any) {
    uni.showToast({ title: e?.message || '保存失败', icon: 'none' })
  } finally {
    busy.value = false
  }
}

async function onTest() {
  busy.value = true
  testMsg.value = ''
  try {
    const body =
      apiKey.value.trim()
        ? {
            provider: provider.value,
            baseUrl: baseUrl.value.trim() || null,
            model: model.value.trim(),
            apiKey: apiKey.value.trim(),
          }
        : undefined
    const r = await testLlmSettings(body)
    testOk.value = r.ok
    testMsg.value = r.message
    uni.showToast({ title: r.ok ? '连通成功' : '连通失败', icon: 'none' })
  } catch (e: any) {
    testOk.value = false
    testMsg.value = e?.message || '测试失败'
  } finally {
    busy.value = false
  }
}

function onClear() {
  uni.showModal({
    title: '仅走平台，限 3 次',
    content:
      '将关闭「启用个人模型」。问 AI / 作业分析改走平台，作业上传每日限 3 次。已保存的 Key 会保留，需要时可再打开。',
    confirmText: '确定',
    confirmColor: '#dc2626',
    success: (r) => {
      if (!r.confirm) return
      void doClear()
    },
  })
}

async function doClear() {
  // 先关 UI 开关，避免微信 switch 状态滞后
  enabled.value = false
  uni.showLoading({ title: '切换中…', mask: true })
  try {
    if (hasApiKey.value || model.value.trim()) {
      const s = await saveLlmSettings({
        provider: provider.value,
        baseUrl: baseUrl.value.trim() || null,
        model: model.value.trim() || currentProvider.value?.defaultModel || 'deepseek-chat',
        apiKey: apiKey.value.trim() || null,
        enabled: false,
      })
      hasApiKey.value = s.hasApiKey
      apiKeyMasked.value = s.apiKeyMasked
      enabled.value = false
      routeHint.value =
        s.effectiveRouteHint ||
        '已关闭个人模型：问 AI / 作业分析走平台，上传每日限 3 次'
      apiKey.value = ''
    } else {
      await deleteLlmSettings()
      hasApiKey.value = false
      apiKeyMasked.value = ''
      apiKey.value = ''
      enabled.value = false
      routeHint.value = '未配置个人模型：问 AI / 作业分析走平台，上传每日限 3 次'
    }
    testMsg.value = ''
    uni.showToast({ title: '已关闭个人模型', icon: 'success' })
  } catch (e: any) {
    uni.showToast({ title: e?.message || '切换失败', icon: 'none' })
  } finally {
    uni.hideLoading()
    busy.value = false
  }
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding: 24rpx 32rpx 80rpx;
  box-sizing: border-box;
}
.banner {
  background: linear-gradient(135deg, #eff6ff, #f8fafc);
  border: 1rpx solid #dbeafe;
  border-radius: 20rpx;
  padding: 28rpx 24rpx;
  margin-bottom: 8rpx;
}
.banner-title {
  display: block;
  font-size: 32rpx;
  font-weight: 700;
  color: #1e293b;
}
.banner-desc {
  display: block;
  margin-top: 10rpx;
  font-size: 24rpx;
  color: #64748b;
  line-height: 1.5;
}
.section-label {
  display: block;
  margin: 28rpx 8rpx 12rpx;
  font-size: 24rpx;
  font-weight: 600;
  color: #64748b;
}
.card {
  background: #fff;
  border-radius: 20rpx;
  box-shadow: 0 2rpx 8rpx rgba(15, 23, 42, 0.04);
}
.title {
  display: block;
  font-size: 28rpx;
  font-weight: 600;
  color: #1e293b;
}
.form {
  padding: 24rpx;
}
.field {
  margin-bottom: 20rpx;
}
.flabel {
  display: block;
  font-size: 24rpx;
  color: #64748b;
  margin-bottom: 10rpx;
}
.finput {
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
  border-radius: 12rpx;
  padding: 20rpx 22rpx;
  font-size: 28rpx;
}
.picker {
  display: flex;
  align-items: center;
  justify-content: space-between;
  min-height: 44rpx;
}
.picker-val {
  flex: 1;
  color: #0f172a;
  word-break: break-all;
  font-size: 26rpx;
  line-height: 1.4;
}
.picker-arrow {
  margin-left: 12rpx;
  color: #94a3b8;
  font-size: 36rpx;
  line-height: 1;
}
.link-toggle {
  display: block;
  margin-top: 10rpx;
  font-size: 22rpx;
  color: #2563eb;
}
.tip {
  display: block;
  margin-top: 8rpx;
  font-size: 22rpx;
  color: #94a3b8;
  line-height: 1.4;
}
.cap-box {
  margin-top: 16rpx;
  padding: 18rpx 20rpx;
  background: #f8fafc;
  border: 1rpx solid #e2e8f0;
  border-radius: 14rpx;
}
.cap-badge {
  display: inline-block;
  font-size: 22rpx;
  font-weight: 600;
  padding: 6rpx 14rpx;
  border-radius: 8rpx;
  margin-bottom: 12rpx;
}
.cap-badge.ok {
  background: #ecfdf5;
  color: #047857;
}
.cap-badge.warn {
  background: #fff7ed;
  color: #c2410c;
}
.cap-block {
  margin-top: 10rpx;
}
.cap-title {
  display: block;
  font-size: 24rpx;
  font-weight: 700;
  margin-bottom: 6rpx;
}
.cap-title.can {
  color: #047857;
}
.cap-title.cannot {
  color: #b45309;
}
.cap-line {
  display: block;
  font-size: 22rpx;
  color: #475569;
  line-height: 1.55;
  padding-left: 4rpx;
}
.cap-line.warn-line {
  color: #9a3412;
}
.switch-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-top: 8rpx;
}
.route {
  display: block;
  margin-top: 16rpx;
  font-size: 22rpx;
  color: #64748b;
  line-height: 1.45;
}
.btn {
  margin-top: 20rpx;
  border-radius: 14rpx;
  font-size: 28rpx;
  font-weight: 600;
}
.btn::after {
  border: none;
}
.btn.primary {
  background: #dbeafe;
  color: #1d4ed8;
}
.btn.primary.solid {
  background: #2563eb;
  color: #fff;
}
.btn.ghost {
  background: #fff;
  color: #dc2626;
  border: 1rpx solid #fecaca;
}
.test-msg {
  display: block;
  margin-top: 24rpx;
  font-size: 24rpx;
  line-height: 1.5;
  padding: 16rpx 20rpx;
  border-radius: 12rpx;
}
.test-msg.ok {
  background: #ecfdf5;
  color: #047857;
}
.test-msg.bad {
  background: #fef2f2;
  color: #b91c1c;
}
.sheet-mask {
  position: fixed;
  left: 0;
  right: 0;
  top: 0;
  bottom: 0;
  background: rgba(15, 23, 42, 0.45);
  z-index: 1000;
  display: flex;
  align-items: flex-end;
}
.sheet {
  width: 100%;
  max-height: 70vh;
  background: #fff;
  border-radius: 24rpx 24rpx 0 0;
  padding-bottom: calc(20rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.sheet-hd {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 28rpx 32rpx 16rpx;
  border-bottom: 1rpx solid #f1f5f9;
}
.sheet-title {
  font-size: 30rpx;
  font-weight: 700;
  color: #0f172a;
}
.sheet-close {
  font-size: 26rpx;
  color: #64748b;
  padding: 8rpx 12rpx;
}
.sheet-body {
  max-height: 56vh;
}
.sheet-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 28rpx 32rpx;
  border-bottom: 1rpx solid #f8fafc;
}
.sheet-item.on {
  background: #eff6ff;
}
.sheet-item-text {
  flex: 1;
  font-size: 28rpx;
  color: #1e293b;
  word-break: break-all;
  line-height: 1.4;
  padding-right: 16rpx;
}
.sheet-check {
  color: #2563eb;
  font-size: 30rpx;
  font-weight: 700;
}
.sheet-empty {
  padding: 48rpx 32rpx;
  text-align: center;
  color: #94a3b8;
  font-size: 26rpx;
}
</style>
