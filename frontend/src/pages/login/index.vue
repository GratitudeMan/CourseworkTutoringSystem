<template>
  <view class="page">
    <view class="top">
      <text class="help" @click="onHelp">帮助</text>
    </view>

    <view class="brand">
      <text class="logo">课业辅导</text>
      <text class="slogan">作业诊断 · 靶向训练 · AI 讲解</text>
    </view>

    <view v-if="alreadyLoggedIn" class="session">
      <text class="session-desc">检测到已有登录会话，可直接进入，或退出后重新登录。</text>
      <button class="btn primary-blue" :loading="loading" @click="enterApp">进入应用</button>
      <button class="btn ghost" :loading="loading" @click="onLogoutRelogin">退出后重新登录</button>
    </view>

    <template v-else>
      <view class="actions">
        <button class="btn primary" @click="goWechat">微信一键登录</button>
        <text class="more" @click="openSheet">其他登录方式 ›</text>
      </view>

      <view class="agree" @click="agreed = !agreed">
        <view :class="['dot', agreed ? 'on' : '']">{{ agreed ? '✓' : '' }}</view>
        <text class="agree-text">
          我已阅读并同意
          <text class="link" @click.stop="openLegal('agreement')">《用户协议》</text>
          <text class="link" @click.stop="openLegal('privacy')">《隐私政策》</text>
          <text class="link" @click.stop="openLegal('disclaimer')">《免责声明》</text>
        </text>
      </view>
    </template>

    <view v-if="showSheet" class="mask" @click="showSheet = false" />
    <view :class="['sheet', showSheet ? 'open' : '']">
      <view class="sheet-head">
        <text class="sheet-title">选择登录方式</text>
        <text class="sheet-close" @click="showSheet = false">✕</text>
      </view>
      <view class="sheet-icons">
        <view class="icon-item" @click="pick('phone')">
          <view class="icon-circle phone"><text class="icon-glyph">机</text></view>
          <text class="icon-label">手机号</text>
        </view>
        <view class="icon-item" @click="pick('email')">
          <view class="icon-circle email"><text class="icon-glyph">邮</text></view>
          <text class="icon-label">邮箱</text>
        </view>
        <view class="icon-item" @click="pick('password')">
          <view class="icon-circle pwd"><text class="icon-glyph">密</text></view>
          <text class="icon-label">账号密码</text>
        </view>
      </view>
      <view class="sheet-agree" @click="agreed = !agreed">
        <view :class="['dot', agreed ? 'on' : '']">{{ agreed ? '✓' : '' }}</view>
        <text class="agree-text">
          我已阅读并同意
          <text class="link" @click.stop="openLegal('agreement')">《用户协议》</text>
          <text class="link" @click.stop="openLegal('privacy')">《隐私政策》</text>
          <text class="link" @click.stop="openLegal('disclaimer')">《免责声明》</text>
        </text>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import { clearAccessToken, hasValidToken } from '@/utils/auth'
import { setLocalProfileReady, syncProfileGate } from '@/utils/studentProfile'
import { fetchAuthMe } from '@/api/auth'
import { getStudentMe } from '@/api/students'

const agreed = ref(false)
const showSheet = ref(false)
const alreadyLoggedIn = ref(false)
const forceLoginForm = ref(false)
const loading = ref(false)

onLoad((q) => {
  if (q?.from === 'logout' || q?.force === '1') forceLoginForm.value = true
})

onMounted(() => {
  if (forceLoginForm.value) {
    alreadyLoggedIn.value = false
    return
  }
  alreadyLoggedIn.value = hasValidToken()
})

function ensureAgree() {
  if (!agreed.value) {
    uni.showToast({ title: '请先勾选协议', icon: 'none' })
    return false
  }
  return true
}

function openSheet() {
  if (!ensureAgree()) return
  showSheet.value = true
}

function goWechat() {
  if (!ensureAgree()) return
  uni.navigateTo({ url: '/pages/login/wechat' })
}

function pick(kind: 'phone' | 'email' | 'password') {
  if (!ensureAgree()) return
  showSheet.value = false
  uni.navigateTo({ url: `/pages/login/${kind}` })
}

function onHelp() {
  uni.navigateTo({ url: '/pages/help/index' })
}

function openLegal(kind: 'agreement' | 'privacy' | 'disclaimer') {
  const url =
    kind === 'agreement'
      ? '/pages/legal/user-agreement'
      : kind === 'privacy'
        ? '/pages/legal/privacy'
        : '/pages/legal/disclaimer'
  uni.navigateTo({ url })
}

async function enterApp() {
  loading.value = true
  try {
    const me = await fetchAuthMe()
    if (!me.hasStudent) {
      const { gateOfficialAccountThenEnter } = await import('@/utils/officialAccountGate')
      await gateOfficialAccountThenEnter('onboarding')
      return
    }
    const student = await getStudentMe().catch(() => null)
    if (!syncProfileGate(student)) {
      const { gateOfficialAccountThenEnter } = await import('@/utils/officialAccountGate')
      await gateOfficialAccountThenEnter('onboarding')
      return
    }
    const { gateOfficialAccountThenEnter } = await import('@/utils/officialAccountGate')
    await gateOfficialAccountThenEnter('home')
  } catch {
    clearAccessToken()
    alreadyLoggedIn.value = false
    uni.showToast({ title: '登录已失效，请重新登录', icon: 'none' })
  } finally {
    loading.value = false
  }
}

function onLogoutRelogin() {
  clearAccessToken()
  setLocalProfileReady(false)
  alreadyLoggedIn.value = false
  forceLoginForm.value = true
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: linear-gradient(180deg, #dbeafe 0%, #f8fafc 42%, #ffffff 100%);
  padding: calc(48rpx + env(safe-area-inset-top)) 56rpx 80rpx;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
}
.top {
  display: flex;
  justify-content: flex-end;
  padding-top: 12rpx;
}
.help {
  font-size: 28rpx;
  color: #94a3b8;
}
.brand {
  margin-top: 140rpx;
  display: flex;
  flex-direction: column;
  align-items: center;
}
.logo {
  font-size: 64rpx;
  font-weight: 800;
  color: #1e293b;
  letter-spacing: 2rpx;
}
.slogan {
  margin-top: 18rpx;
  font-size: 26rpx;
  color: #64748b;
}
.session {
  margin-top: 80rpx;
  display: flex;
  flex-direction: column;
  gap: 20rpx;
}
.session-desc {
  font-size: 26rpx;
  color: #64748b;
  line-height: 1.5;
  margin-bottom: 12rpx;
}
.actions {
  margin-top: 140rpx;
  display: flex;
  flex-direction: column;
  align-items: center;
}
.btn {
  width: 100%;
  height: 96rpx;
  line-height: 96rpx;
  border-radius: 20rpx;
  font-size: 32rpx;
  font-weight: 600;
  border: none;
}
.btn::after {
  border: none;
}
.btn.primary {
  background: #07c160;
  color: #fff;
  box-shadow: 0 10rpx 24rpx rgba(7, 193, 96, 0.28);
}
.btn.primary-blue {
  background: #2563eb;
  color: #fff;
}
.btn.ghost {
  background: #f1f5f9;
  color: #475569;
}
.more {
  margin-top: 36rpx;
  padding: 12rpx 24rpx;
  font-size: 28rpx;
  color: #2563eb;
  font-weight: 500;
}
.agree {
  margin-top: auto;
  display: flex;
  align-items: flex-start;
  gap: 12rpx;
  padding-top: 48rpx;
}
.dot {
  width: 32rpx;
  height: 32rpx;
  border-radius: 50%;
  border: 2rpx solid #cbd5e1;
  flex-shrink: 0;
  margin-top: 4rpx;
  font-size: 20rpx;
  color: #fff;
  display: flex;
  align-items: center;
  justify-content: center;
}
.dot.on {
  background: #2563eb;
  border-color: #2563eb;
}
.agree-text {
  font-size: 22rpx;
  color: #94a3b8;
  line-height: 1.55;
  flex: 1;
}
.link {
  color: #64748b;
}
.mask {
  position: fixed;
  left: 0;
  right: 0;
  top: 0;
  bottom: 0;
  background: rgba(15, 23, 42, 0.4);
  z-index: 40;
}
.sheet {
  position: fixed;
  left: 0;
  right: 0;
  bottom: 0;
  z-index: 50;
  background: #fff;
  border-radius: 32rpx 32rpx 0 0;
  padding: 32rpx 40rpx calc(40rpx + env(safe-area-inset-bottom));
  transform: translateY(110%);
  transition: transform 0.28s ease;
  box-shadow: 0 -8rpx 32rpx rgba(15, 23, 42, 0.08);
}
.sheet.open {
  transform: translateY(0);
}
.sheet-head {
  display: flex;
  align-items: center;
  justify-content: center;
  position: relative;
  margin-bottom: 48rpx;
}
.sheet-title {
  font-size: 32rpx;
  font-weight: 600;
  color: #1e293b;
}
.sheet-close {
  position: absolute;
  right: 0;
  font-size: 36rpx;
  color: #94a3b8;
  padding: 8rpx;
}
.sheet-icons {
  display: flex;
  justify-content: center;
  gap: 72rpx;
  margin-bottom: 56rpx;
}
.icon-item {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 16rpx;
}
.icon-circle {
  width: 112rpx;
  height: 112rpx;
  border-radius: 50%;
  border: 2rpx solid #e2e8f0;
  display: flex;
  align-items: center;
  justify-content: center;
  background: #f8fafc;
}
.icon-circle.phone {
  background: #eff6ff;
  border-color: #bfdbfe;
}
.icon-circle.email {
  background: #f0fdf4;
  border-color: #bbf7d0;
}
.icon-circle.pwd {
  background: #fff7ed;
  border-color: #fed7aa;
}
.icon-glyph {
  font-size: 34rpx;
  font-weight: 700;
  color: #334155;
}
.icon-label {
  font-size: 24rpx;
  color: #64748b;
}
.sheet-agree {
  display: flex;
  align-items: flex-start;
  gap: 12rpx;
}
</style>
