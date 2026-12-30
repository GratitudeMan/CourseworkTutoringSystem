<template>
  <view class="page">
    <text class="title">绑定手机号</text>
    <text class="sub">邮箱已验证通过，请绑定手机号以便账号找回与通知</text>

    <view class="field">
      <text class="cc">+86</text>
      <view class="divider" />
      <input
        v-model="phone"
        class="input"
        type="number"
        maxlength="11"
        placeholder="请输入手机号码"
        :disabled="loading"
      />
    </view>

    <button class="btn" :loading="loading" :disabled="loading" @click="onBind">确认绑定</button>
  </view>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { updateAuthAccount } from '@/api/auth'
import { setStoredAuthUser } from '@/utils/auth'
import { continueAfterAuth } from '@/utils/loginFlow'

const phone = ref('')
const loading = ref(false)

async function onBind() {
  const p = phone.value.trim()
  if (!/^1\d{10}$/.test(p)) {
    uni.showToast({ title: '请输入正确的手机号', icon: 'none' })
    return
  }
  loading.value = true
  try {
    const user = await updateAuthAccount(p)
    setStoredAuthUser(user)
    uni.showToast({ title: '绑定成功', icon: 'success' })
    // 绑定成功后引导设置登录密码
    setTimeout(() => continueAfterAuth(user), 400)
  } catch (e: any) {
    uni.showToast({ title: e?.message || '绑定失败', icon: 'none' })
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
  display: flex;
  align-items: center;
  background: #fff;
  border: 2rpx solid #e2e8f0;
  border-radius: 16rpx;
  padding: 24rpx 28rpx;
}
.cc {
  font-size: 30rpx;
  color: #1e293b;
  font-weight: 600;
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
  height: 48rpx;
}
.btn {
  margin-top: 48rpx;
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
