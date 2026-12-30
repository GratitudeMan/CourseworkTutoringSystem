<template>
  <view class="page">
    <text class="title">设置登录密码</text>
    <text class="sub">设置后可使用手机号或邮箱 + 密码登录</text>

    <view class="field">
      <input
        v-model="password"
        class="input"
        password
        maxlength="64"
        placeholder="请输入密码（至少 6 位）"
        :disabled="loading"
      />
    </view>
    <view class="field">
      <input
        v-model="confirm"
        class="input"
        password
        maxlength="64"
        placeholder="请再次确认密码"
        :disabled="loading"
      />
    </view>

    <button class="btn" :loading="loading" :disabled="loading" @click="onSubmit">完成设置</button>
  </view>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { setLoginPassword } from '@/api/auth'
import { setStoredAuthUser } from '@/utils/auth'
import { enterAppAfterAuth } from '@/utils/loginFlow'

const password = ref('')
const confirm = ref('')
const loading = ref(false)

async function onSubmit() {
  const pwd = password.value
  if (pwd.length < 6) {
    uni.showToast({ title: '密码至少 6 位', icon: 'none' })
    return
  }
  if (pwd !== confirm.value) {
    uni.showToast({ title: '两次密码不一致', icon: 'none' })
    return
  }
  loading.value = true
  try {
    const user = await setLoginPassword(pwd)
    setStoredAuthUser(user)
    uni.showToast({ title: '密码已设置', icon: 'success' })
    setTimeout(() => enterAppAfterAuth(user.hasStudent), 400)
  } catch (e: any) {
    uni.showToast({ title: e?.message || '设置失败', icon: 'none' })
  } finally {
    loading.value = false
  }
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: linear-gradient(180deg, #dbeafe 0%, #f8fafc 40%, #fff 100%);
  padding: 80rpx 48rpx 80rpx;
  box-sizing: border-box;
}
.title {
  display: block;
  font-size: 44rpx;
  font-weight: 800;
  color: #1e293b;
  text-align: center;
}
.sub {
  display: block;
  margin-top: 16rpx;
  margin-bottom: 64rpx;
  font-size: 26rpx;
  color: #64748b;
  text-align: center;
  line-height: 1.5;
}
.field {
  margin-bottom: 28rpx;
  background: #fff;
  border: 2rpx solid #e2e8f0;
  border-radius: 16rpx;
  padding: 24rpx 28rpx;
}
.input {
  width: 100%;
  font-size: 30rpx;
  height: 48rpx;
}
.btn {
  margin-top: 32rpx;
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
</style>
