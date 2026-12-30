<template>
  <view class="page">
    <view class="nav">
      <text class="back" @click="goBack">‹</text>
      <text class="help" @click="goHelp">帮助</text>
    </view>

    <text class="title">账号密码登录</text>
    <text class="sub">使用手机号或邮箱 + 密码登录</text>

    <view class="field">
      <input v-model="userName" class="input" placeholder="请输入手机号或邮箱" />
    </view>
    <view class="field">
      <input v-model="password" class="input" password placeholder="请输入密码" />
    </view>
    <view class="field code-row">
      <input v-model="captchaCode" class="input" maxlength="6" placeholder="请输入图形验证码" />
      <image
        v-if="captchaImg"
        class="captcha-img"
        :src="captchaImg"
        mode="aspectFit"
        @click="loadCaptcha"
      />
      <view v-else class="captcha-box" @click="loadCaptcha">点击刷新</view>
    </view>

    <view class="links">
      <text class="link" @click="go('/pages/login/phone')">⇅ 手机号登录</text>
      <text class="link muted" @click="go('/pages/login/email')">邮箱登录</text>
    </view>

    <button class="btn" :loading="loading" @click="onSubmit">登录</button>
    <text class="demo">首次登录请用验证码注册，绑定手机后设置密码</text>

    <view class="agree" @click="agreed = !agreed">
      <view :class="['dot', agreed ? 'on' : '']">{{ agreed ? '✓' : '' }}</view>
      <text class="agree-text">
        我已阅读并同意
        <text class="dark" @click.stop="go('/pages/legal/user-agreement')">《用户协议》</text>
        <text class="dark" @click.stop="go('/pages/legal/privacy')">《隐私政策》</text>
        <text class="dark" @click.stop="go('/pages/legal/disclaimer')">《免责声明》</text>
      </text>
    </view>
  </view>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { fetchCaptcha, passwordLogin } from '@/api/auth'
import { completeLogin } from '@/utils/loginFlow'

const userName = ref('')
const password = ref('')
const captchaId = ref('')
const captchaCode = ref('')
const captchaImg = ref('')
const agreed = ref(true)
const loading = ref(false)

function goBack() {
  uni.navigateBack({ fail: () => uni.reLaunch({ url: '/pages/login/index' }) })
}
function goHelp() {
  uni.navigateTo({ url: '/pages/help/index' })
}
function go(url: string) {
  uni.navigateTo({ url })
}
function toast(title: string) {
  uni.showToast({ title, icon: 'none' })
}

async function loadCaptcha() {
  try {
    const c = await fetchCaptcha()
    captchaId.value = c.captchaId
    captchaImg.value = c.imageBase64
    captchaCode.value = ''
  } catch (e: any) {
    toast(e?.message || '验证码加载失败')
  }
}

async function onSubmit() {
  if (!agreed.value) {
    toast('请先勾选协议')
    return
  }
  if (!userName.value.trim() || !password.value) {
    toast('请填写手机号/邮箱和密码')
    return
  }
  if (!captchaCode.value.trim()) {
    toast('请填写图形验证码')
    return
  }
  loading.value = true
  try {
    const r = await passwordLogin(
      userName.value.trim(),
      password.value,
      captchaId.value,
      captchaCode.value.trim(),
    )
    await completeLogin(r, 'password')
  } catch (e: any) {
    toast(e?.message || '登录失败')
    loadCaptcha()
  } finally {
    loading.value = false
  }
}

onMounted(loadCaptcha)
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #fff;
  padding: calc(16rpx + env(safe-area-inset-top)) 48rpx 60rpx;
  box-sizing: border-box;
}
.nav {
  display: flex;
  justify-content: space-between;
  align-items: center;
  height: 80rpx;
}
.back {
  font-size: 56rpx;
  color: #1e293b;
  line-height: 1;
  padding: 0 12rpx;
}
.help {
  font-size: 28rpx;
  color: #94a3b8;
}
.title {
  display: block;
  margin-top: 72rpx;
  text-align: center;
  font-size: 48rpx;
  font-weight: 700;
  color: #1e293b;
}
.sub {
  display: block;
  margin-top: 16rpx;
  text-align: center;
  font-size: 24rpx;
  color: #94a3b8;
}
.field {
  margin-top: 40rpx;
  border-bottom: 1rpx solid #e2e8f0;
  padding: 20rpx 0;
}
.code-row {
  display: flex;
  align-items: center;
}
.input {
  flex: 1;
  font-size: 30rpx;
  height: 56rpx;
}
.captcha-img,
.captcha-box {
  width: 180rpx;
  height: 64rpx;
  margin-left: 16rpx;
  border-radius: 12rpx;
  background: #eff6ff;
  border: 1rpx solid #bfdbfe;
}
.captcha-box {
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 22rpx;
  color: #2563eb;
}
.links {
  display: flex;
  justify-content: space-between;
  margin-top: 28rpx;
}
.link {
  font-size: 24rpx;
  color: #64748b;
}
.link.muted {
  color: #94a3b8;
}
.btn {
  margin-top: 56rpx;
  height: 96rpx;
  line-height: 96rpx;
  border-radius: 20rpx;
  background: #2563eb;
  color: #fff;
  font-size: 32rpx;
  font-weight: 600;
  border: none;
}
.btn::after {
  border: none;
}
.demo {
  display: block;
  margin-top: 16rpx;
  text-align: center;
  font-size: 22rpx;
  color: #cbd5e1;
}
.agree {
  margin-top: 36rpx;
  display: flex;
  gap: 12rpx;
  align-items: flex-start;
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
}
.dark {
  color: #64748b;
}
</style>
