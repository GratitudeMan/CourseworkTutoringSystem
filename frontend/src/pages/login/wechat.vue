<template>
  <view class="page">
    <view class="bg-orb orb-a" />
    <view class="bg-orb orb-b" />

    <view class="nav">
      <view class="nav-back" @click="goBack">
        <text class="nav-chevron">‹</text>
        <text class="nav-label">返回</text>
      </view>
    </view>

    <view class="hero">
      <view class="logo-ring">
        <view class="logo-mark"><text class="logo-text">课</text></view>
      </view>
      <text class="brand">课业辅导</text>
      <text class="tagline">用微信身份快速进入学习助手</text>
    </view>

    <!-- #ifdef MP-WEIXIN -->
    <view class="panel">
      <text class="panel-title">确认登录身份</text>
      <text class="panel-desc">点选下方输入框，使用你的微信昵称</text>

      <view class="nick-field" :class="{ ready: !!wxNickName.trim() }">
        <input
          v-model="wxNickName"
          class="nick-input"
          type="nickname"
          maxlength="32"
          placeholder="点这里选用微信昵称"
          @blur="onNickBlur"
        />
      </view>

      <view class="identity">
        <view class="avatar" :class="{ on: !!wxNickName.trim() }">{{ avatarText }}</view>
        <view class="identity-meta">
          <text class="identity-name">{{ wxNickName.trim() || '尚未选择昵称' }}</text>
          <text class="identity-hint">{{
            wxNickName.trim() ? '将展示在个人中心' : '登录前请先完成昵称选择'
          }}</text>
        </view>
        <view v-if="wxNickName.trim()" class="badge">已选</view>
      </view>
    </view>

    <view class="actions">
      <button
        class="cta primary"
        :class="{ muted: !wxNickName.trim() }"
        :loading="loading"
        :disabled="loading"
        @click="onAllowLogin"
      >
        {{ loading ? '登录中…' : '同意并登录' }}
      </button>
      <view class="secondary-row">
        <text class="link-quiet" :class="{ disabled: loading }" @click="!loading && goBack()">暂不登录</text>
        <text class="dot-sep">·</text>
        <text class="link-quiet accent" :class="{ disabled: loading }" @click="!loading && go('/pages/login/phone')">
          手机号登录
        </text>
      </view>
    </view>
    <!-- #endif -->

    <!-- #ifndef MP-WEIXIN -->
    <view class="panel">
      <text class="panel-title">请在微信中打开</text>
      <text class="panel-desc">微信登录仅支持小程序环境，请改用手机号或邮箱登录。</text>
    </view>
    <view class="actions">
      <button class="cta primary" @click="go('/pages/login/phone')">手机号登录</button>
      <view class="secondary-row">
        <text class="link-quiet" @click="goBack()">返回</text>
      </view>
    </view>
    <!-- #endif -->
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { wechatLogin } from '@/api/auth'
import { completeLogin } from '@/utils/loginFlow'

const wxNickName = ref('')
const loading = ref(false)

const avatarText = computed(() => {
  const n = wxNickName.value.trim()
  return n ? n.slice(0, 1) : '微'
})

function goBack() {
  uni.navigateBack({ fail: () => uni.reLaunch({ url: '/pages/login/index' }) })
}
function go(url: string) {
  uni.navigateTo({ url })
}
function toast(title: string) {
  uni.showToast({ title, icon: 'none' })
}
function onNickBlur(e: { detail?: { value?: string } }) {
  const v = (e?.detail?.value || wxNickName.value || '').trim()
  if (v) wxNickName.value = v
}

async function finishWechatLogin() {
  let nick = wxNickName.value.trim()
  if (!nick || nick === '微信用户' || nick === 'WeChat User') {
    nick = await tryGetWxNickName()
    if (nick) wxNickName.value = nick
  }
  if (!nick) {
    toast('请先点选微信昵称')
    throw new Error('请先选用微信昵称')
  }

  const loginRes = await new Promise<UniApp.LoginRes>((resolve, reject) => {
    uni.login({
      provider: 'weixin',
      timeout: 10000,
      success: resolve,
      fail: (err) => {
        const msg = err?.errMsg || ''
        reject(
          new Error(
            /timeout/i.test(msg)
              ? '微信登录超时，请检查网络后重试'
              : msg || '微信登录失败',
          ),
        )
      },
    })
  })
  if (!loginRes.code) throw new Error('未获取到微信登录凭证')

  const r = await wechatLogin({
    code: loginRes.code,
    nickName: nick,
  })
  await completeLogin(r, 'wechat')
}

function tryGetWxNickName(): Promise<string> {
  return new Promise((resolve) => {
    uni.getUserProfile({
      desc: '用于完善账号信息',
      success: (res) => {
        const n = (res.userInfo?.nickName || '').trim()
        if (n && n !== '微信用户' && n !== 'WeChat User') resolve(n)
        else resolve('')
      },
      fail: () => resolve(''),
    })
  })
}

async function onAllowLogin() {
  // #ifdef MP-WEIXIN
  if (!wxNickName.value.trim()) {
    toast('请先点选微信昵称')
    return
  }
  loading.value = true
  try {
    await finishWechatLogin()
  } catch (err: any) {
    const msg = String(err?.message || '')
    if (!msg.includes('微信昵称')) toast(msg || '微信登录失败')
  } finally {
    loading.value = false
  }
  // #endif
}
</script>

<style scoped>
.page {
  position: relative;
  min-height: 100vh;
  overflow: hidden;
  background: linear-gradient(165deg, #e8f1ff 0%, #f5f8fc 38%, #ffffff 72%);
  padding: calc(12rpx + env(safe-area-inset-top)) 40rpx calc(48rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
}
.bg-orb {
  position: absolute;
  border-radius: 50%;
  filter: blur(2rpx);
  pointer-events: none;
}
.orb-a {
  width: 420rpx;
  height: 420rpx;
  top: -120rpx;
  right: -100rpx;
  background: radial-gradient(circle, rgba(37, 99, 235, 0.16), transparent 68%);
}
.orb-b {
  width: 360rpx;
  height: 360rpx;
  bottom: 120rpx;
  left: -140rpx;
  background: radial-gradient(circle, rgba(14, 165, 233, 0.12), transparent 70%);
}
.nav {
  position: relative;
  z-index: 1;
  height: 72rpx;
  display: flex;
  align-items: center;
}
.nav-back {
  display: flex;
  align-items: center;
  gap: 4rpx;
  padding: 8rpx 4rpx;
}
.nav-chevron {
  font-size: 44rpx;
  line-height: 1;
  color: #334155;
  font-weight: 300;
}
.nav-label {
  font-size: 28rpx;
  color: #64748b;
}
.hero {
  position: relative;
  z-index: 1;
  margin-top: 36rpx;
  display: flex;
  flex-direction: column;
  align-items: center;
}
.logo-ring {
  padding: 8rpx;
  border-radius: 28rpx;
  background: rgba(255, 255, 255, 0.7);
  box-shadow: 0 12rpx 40rpx rgba(37, 99, 235, 0.12);
}
.logo-mark {
  width: 96rpx;
  height: 96rpx;
  border-radius: 22rpx;
  background: linear-gradient(145deg, #3b82f6, #1d4ed8);
  display: flex;
  align-items: center;
  justify-content: center;
}
.logo-text {
  color: #fff;
  font-size: 42rpx;
  font-weight: 800;
  letter-spacing: 2rpx;
}
.brand {
  margin-top: 28rpx;
  font-size: 44rpx;
  font-weight: 800;
  color: #0f172a;
  letter-spacing: 2rpx;
}
.tagline {
  margin-top: 12rpx;
  font-size: 26rpx;
  color: #64748b;
}
.panel {
  position: relative;
  z-index: 1;
  margin-top: 48rpx;
  padding: 36rpx 32rpx 32rpx;
  border-radius: 28rpx;
  background: rgba(255, 255, 255, 0.92);
  border: 1rpx solid rgba(226, 232, 240, 0.9);
  box-shadow: 0 16rpx 48rpx rgba(15, 23, 42, 0.06);
}
.panel-title {
  display: block;
  font-size: 32rpx;
  font-weight: 700;
  color: #0f172a;
}
.panel-desc {
  display: block;
  margin-top: 10rpx;
  font-size: 24rpx;
  color: #94a3b8;
  line-height: 1.5;
}
.nick-field {
  margin-top: 28rpx;
  padding: 8rpx 24rpx;
  border-radius: 18rpx;
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
  transition: border-color 0.2s ease, background 0.2s ease;
}
.nick-field.ready {
  background: #eff6ff;
  border-color: #93c5fd;
}
.nick-input {
  height: 72rpx;
  font-size: 28rpx;
  color: #0f172a;
}
.identity {
  margin-top: 28rpx;
  display: flex;
  align-items: center;
  gap: 20rpx;
  padding: 20rpx;
  border-radius: 18rpx;
  background: #f8fafc;
}
.avatar {
  width: 80rpx;
  height: 80rpx;
  border-radius: 50%;
  background: #e2e8f0;
  color: #64748b;
  font-size: 30rpx;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
}
.avatar.on {
  background: linear-gradient(145deg, #60a5fa, #2563eb);
  color: #fff;
}
.identity-meta {
  flex: 1;
  min-width: 0;
}
.identity-name {
  display: block;
  font-size: 28rpx;
  font-weight: 600;
  color: #1e293b;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.identity-hint {
  display: block;
  margin-top: 6rpx;
  font-size: 22rpx;
  color: #94a3b8;
}
.badge {
  flex-shrink: 0;
  padding: 6rpx 14rpx;
  border-radius: 999rpx;
  font-size: 20rpx;
  font-weight: 600;
  color: #1d4ed8;
  background: #dbeafe;
}
.actions {
  position: relative;
  z-index: 1;
  margin-top: auto;
  padding-top: 48rpx;
  display: flex;
  flex-direction: column;
  align-items: stretch;
  gap: 28rpx;
}
.cta {
  height: 96rpx;
  line-height: 96rpx;
  border-radius: 48rpx;
  font-size: 32rpx;
  font-weight: 650;
  border: none;
}
.cta::after {
  border: none;
}
.cta.primary {
  color: #fff;
  background: linear-gradient(135deg, #3b82f6 0%, #2563eb 55%, #1d4ed8 100%);
  box-shadow: 0 14rpx 32rpx rgba(37, 99, 235, 0.32);
}
.cta.primary.muted {
  opacity: 0.55;
  box-shadow: none;
}
.secondary-row {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 16rpx;
}
.link-quiet {
  font-size: 26rpx;
  color: #94a3b8;
  padding: 8rpx 4rpx;
}
.link-quiet.accent {
  color: #2563eb;
  font-weight: 500;
}
.link-quiet.disabled {
  opacity: 0.4;
}
.dot-sep {
  font-size: 26rpx;
  color: #cbd5e1;
}
</style>
