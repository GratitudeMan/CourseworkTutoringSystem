<template>
  <view class="page">
    <view class="nav">
      <text class="back" @click="goBack">‹</text>
      <text class="help" @click="goHelp">帮助</text>
    </view>

    <text class="title">手机号登录</text>
    <text class="sub">未注册的手机号登录成功后将自动注册</text>

    <view class="field phone-row">
      <text class="cc">+86</text>
      <view class="divider" />
      <input v-model="phone" class="input" type="number" maxlength="11" placeholder="请输入手机号码" />
    </view>
    <view class="field code-row">
      <input v-model="code" class="input" type="number" maxlength="6" placeholder="请输入验证码" />
      <text class="get-code" :class="{ disabled: codeLeft > 0 || loading }" @click="onGetCode">
        {{ codeLeft > 0 ? `${codeLeft}s` : '获取验证码' }}
      </text>
    </view>

    <view class="links">
      <text class="link" @click="go('/pages/login/password')">⇅ 密码登录</text>
      <text class="link muted" @click="go('/pages/login/email')">邮箱登录</text>
    </view>

    <button class="btn" :loading="loading" @click="onSubmit">验证并登录</button>
    <text class="demo">演示：13800000001 · 验证码 123456</text>

    <view class="agree" @click="agreed = !agreed">
      <view :class="['dot', agreed ? 'on' : '']">{{ agreed ? '✓' : '' }}</view>
      <text class="agree-text">
        我已阅读并同意
        <text class="dark" @click.stop="go('/pages/legal/user-agreement')">《用户协议》</text>
        <text class="dark" @click.stop="go('/pages/legal/privacy')">《隐私政策》</text>
        <text class="dark" @click.stop="go('/pages/legal/disclaimer')">《免责声明》</text>
      </text>
    </view>

    <view class="bottom-icons">
      <view class="circle wx" @click="go('/pages/login/wechat')">微</view>
      <view class="circle mail" @click="go('/pages/login/email')">邮</view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { onUnmounted, ref } from 'vue'
import { phoneLogin, sendSmsCode } from '@/api/auth'
import { completeLogin } from '@/utils/loginFlow'

const phone = ref('')
const code = ref('')
const agreed = ref(true)
const loading = ref(false)
const codeLeft = ref(0)
let timer: ReturnType<typeof setInterval> | null = null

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

async function onGetCode() {
  if (codeLeft.value > 0 || loading.value) return
  if (!/^1\d{10}$/.test(phone.value.trim())) {
    toast('请输入正确手机号')
    return
  }
  try {
    await sendSmsCode(phone.value.trim())
    toast('验证码已发送')
    codeLeft.value = 60
    timer = setInterval(() => {
      codeLeft.value -= 1
      if (codeLeft.value <= 0 && timer) {
        clearInterval(timer)
        timer = null
      }
    }, 1000)
  } catch (e: any) {
    toast(e?.message || '发送失败')
  }
}

async function onSubmit() {
  if (!agreed.value) {
    toast('请先勾选协议')
    return
  }
  if (!/^1\d{10}$/.test(phone.value.trim())) {
    toast('请输入正确手机号')
    return
  }
  if (!code.value.trim()) {
    toast('请填写验证码')
    return
  }
  loading.value = true
  try {
    const r = await phoneLogin(phone.value.trim(), code.value.trim())
    await completeLogin(r, 'phone')
  } catch (e: any) {
    toast(e?.message || '登录失败')
  } finally {
    loading.value = false
  }
}

onUnmounted(() => {
  if (timer) clearInterval(timer)
})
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
.phone-row,
.code-row {
  display: flex;
  align-items: center;
}
.cc {
  font-size: 30rpx;
  color: #1e293b;
  font-weight: 500;
  padding-right: 20rpx;
}
.divider {
  width: 2rpx;
  height: 32rpx;
  background: #e2e8f0;
  margin-right: 20rpx;
}
.input {
  flex: 1;
  font-size: 30rpx;
  height: 56rpx;
}
.get-code {
  font-size: 28rpx;
  color: #2563eb;
  white-space: nowrap;
  padding-left: 16rpx;
}
.get-code.disabled {
  color: #94a3b8;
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
.bottom-icons {
  margin-top: 100rpx;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 28rpx;
}
.circle {
  width: 80rpx;
  height: 80rpx;
  border-radius: 50%;
  border: 2rpx solid #e2e8f0;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 28rpx;
  color: #334155;
  font-weight: 700;
}
.circle.wx {
  background: #07c160;
  color: #fff;
  border-color: #07c160;
}
.circle.mail {
  background: #eff6ff;
  color: #2563eb;
  border-color: #bfdbfe;
}
</style>
