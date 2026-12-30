<template>
  <view class="page">
    <view class="profile card" @click="goProfile">
      <image v-if="avatarUrl" class="avatar-img" :src="avatarUrl" mode="aspectFill" />
      <view v-else class="avatar">{{ avatarText }}</view>
      <view class="info">
        <text class="name">{{ displayName }}</text>
        <text class="sub">{{ gradeText }} · 数学</text>
        <text class="auth">{{ authLabel }}{{ accountNick ? ` · ${accountNick}` : '' }}</text>
      </view>
      <text class="arrow">›</text>
    </view>

    <text class="section-label">个人设置</text>
    <view class="card list">
      <view class="row" @click="goProfile">
        <view class="row-main">
          <text class="title">孩子档案</text>
          <text class="meta">昵称与年级</text>
        </view>
        <text class="value">{{ gradeText || '未设置' }}</text>
        <text class="arrow">›</text>
      </view>
      <view class="row" @click="goLlm">
        <view class="row-main">
          <text class="title">AI 模型（问 AI）</text>
          <text class="meta">元宝 / 千问 / DeepSeek / OpenAI / 豆包 · 平台兜底</text>
        </view>
        <text class="arrow">›</text>
      </view>
      <view class="row last">
        <view class="row-main">
          <text class="title">当前学科</text>
          <text class="meta">MVP 暂不支持切换</text>
        </view>
        <text class="value">数学</text>
      </view>
    </view>
    <text class="section-label">账号信息</text>
    <view class="card list">
      <view class="row">
        <view class="row-main">
          <text class="title">微信名称</text>
          <text class="meta">微信登录时自动落库</text>
        </view>
        <text class="value">{{ accountNick || '未设置' }}</text>
      </view>
      <view class="row last">
        <view class="row-main">
          <text class="title">手机号</text>
          <text class="meta">微信授权时自动落库</text>
        </view>
        <text class="value">{{ accountPhone || '未绑定' }}</text>
      </view>
    </view>


    <text class="section-label">账号设置</text>
    <view class="card list">
      <view class="row">
        <view class="row-main">
          <text class="title">登录方式</text>
          <text class="meta">当前登录身份</text>
        </view>
        <text class="value">{{ authLabel }}</text>
      </view>
      <view v-if="accountPhone || accountUserName" class="row">
        <view class="row-main">
          <text class="title">账号信息</text>
          <text class="meta">已写入用户表</text>
        </view>
        <text class="value">{{ accountPhone || accountUserName }}</text>
      </view>
      <view class="row" @click="confirmSwitch">
        <view class="row-main">
          <text class="title">切换账号</text>
          <text class="meta">使用其他微信 / 手机号 / 账号</text>
        </view>
        <text class="arrow">›</text>
      </view>
      <view class="row last" @click="confirmLogout">
        <view class="row-main">
          <text class="title danger">退出登录</text>
        </view>
        <text class="arrow">›</text>
      </view>
    </view>

    <text class="section-label">通知与帮助</text>
    <view class="card list">
      <view class="row">
        <view class="row-main">
          <text class="title">分析完成通知</text>
          <text class="meta">微信订阅消息</text>
        </view>
        <text class="value muted">暂未开通</text>
      </view>
      <view class="row" @click="onHelp">
        <view class="row-main">
          <text class="title">使用帮助</text>
        </view>
        <text class="arrow">›</text>
      </view>
      <view class="row last" @click="onAbout">
        <view class="row-main">
          <text class="title">关于</text>
          <text class="meta">课业助手 MVP</text>
        </view>
        <text class="value muted">v0.1</text>
      </view>
    </view>

    <view class="oa-settings">
      <OfficialAccountGuide mode="manage" />
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import OfficialAccountGuide from '@/components/OfficialAccountGuide.vue'
import { fetchAuthMe } from '@/api/auth'
import { getStudentMe } from '@/api/students'
import {
  getLoginMethod,
  getStoredAuthUser,
  loginMethodLabel,
  logoutToLogin,
  setStoredAuthUser,
} from '@/utils/auth'
import { gradeSemesterLabel } from '@/utils/studentProfile'

const nickName = ref('')
const grade = ref(0)
const semester = ref(0)
const accountNick = ref('')
const accountPhone = ref('')
const accountUserName = ref('')
const avatarUrl = ref('')
const authLabel = computed(() => loginMethodLabel(getLoginMethod()))

const gradeText = computed(() => gradeSemesterLabel(grade.value, semester.value))
const displayName = computed(
  () => nickName.value || accountNick.value || '未设置昵称',
)
const avatarText = computed(() => {
  const n = displayName.value.trim()
  return n && n !== '未设置昵称' ? n.slice(0, 1) : '孩'
})

onShow(async () => {
  const authUser = getStoredAuthUser()
  accountNick.value = authUser?.nickName?.trim() || ''
  accountPhone.value = authUser?.phone?.trim() || ''
  accountUserName.value = authUser?.userName?.trim() || ''
  avatarUrl.value = authUser?.avatarUrl?.trim() || ''

  try {
    const authMe = await fetchAuthMe()
    setStoredAuthUser(authMe)
    accountNick.value = authMe.nickName?.trim() || accountNick.value
    accountPhone.value = authMe.phone?.trim() || accountPhone.value
    accountUserName.value = authMe.userName?.trim() || accountUserName.value
    avatarUrl.value = authMe.avatarUrl?.trim() || avatarUrl.value
  } catch {
    // 本地缓存回退
  }

  try {
    const me = await getStudentMe()
    nickName.value = me?.nickName?.trim() || ''
    grade.value = me?.grade || 0
    semester.value = me?.semester || 0
    if (!nickName.value && accountNick.value) nickName.value = accountNick.value
  } catch {
    nickName.value = accountNick.value || ''
    grade.value = 0
    semester.value = 0
  }
})




function goProfile() {
  uni.navigateTo({ url: '/pages/onboarding/index?mode=edit' })
}

function goLlm() {
  uni.navigateTo({ url: '/pages/settings/llm' })
}

function confirmLogout() {
  uni.showModal({
    title: '退出登录',
    content: '退出后需重新登录，是否继续？',
    confirmText: '退出',
    confirmColor: '#dc2626',
    success: (r) => {
      if (r.confirm) logoutToLogin()
    },
  })
}

function confirmSwitch() {
  uni.showModal({
    title: '切换账号',
    content: '将退出当前账号并返回登录页，可用其他微信、手机号或账号登录。',
    confirmText: '去登录',
    confirmColor: '#2563eb',
    success: (r) => {
      if (r.confirm) logoutToLogin()
    },
  })
}

function onHelp() {
  uni.navigateTo({ url: '/pages/help/index' })
}

function onAbout() {
  uni.showModal({
    title: '关于课业助手',
    content: '课业助手 MVP v0.1\n小学作业分析与靶向训练',
    showCancel: false,
  })
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding: 24rpx 32rpx 80rpx;
  box-sizing: border-box;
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
.profile {
  display: flex;
  align-items: center;
  gap: 24rpx;
  padding: 28rpx 24rpx;
}
.avatar,
.avatar-img {
  width: 96rpx;
  height: 96rpx;
  border-radius: 50%;
  flex-shrink: 0;
  background: #dbeafe;
}
.avatar {
  color: #2563eb;
  font-size: 36rpx;
  font-weight: 700;
  display: flex;
  align-items: center;
  justify-content: center;
}
.info {
  flex: 1;
  min-width: 0;
}
.name {
  display: block;
  font-size: 34rpx;
  font-weight: 700;
  color: #1e293b;
}
.sub,
.auth {
  display: block;
  margin-top: 6rpx;
  font-size: 24rpx;
  color: #64748b;
}
.auth {
  color: #94a3b8;
  font-size: 22rpx;
}
.identity {
  padding: 24rpx;
}
.field {
  margin-bottom: 18rpx;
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
.save-btn {
  margin-top: 8rpx;
  background: #2563eb;
  color: #fff;
  font-size: 28rpx;
  font-weight: 600;
  border-radius: 14rpx;
  border: none;
}
.save-btn::after {
  border: none;
}
.id-tip {
  display: block;
  margin-top: 14rpx;
  font-size: 22rpx;
  color: #94a3b8;
  line-height: 1.45;
}
.list .row {
  display: flex;
  align-items: center;
  padding: 28rpx 24rpx;
  border-bottom: 1rpx solid #f1f5f9;
}
.list .row.last {
  border-bottom: none;
}
.row-main {
  flex: 1;
  min-width: 0;
}
.title {
  display: block;
  font-size: 30rpx;
  font-weight: 500;
  color: #1e293b;
}
.title.danger {
  color: #dc2626;
}
.meta {
  display: block;
  margin-top: 6rpx;
  font-size: 22rpx;
  color: #94a3b8;
}
.value {
  font-size: 26rpx;
  color: #64748b;
  margin-right: 8rpx;
}
.value.muted {
  color: #94a3b8;
}
.arrow {
  color: #cbd5e1;
  font-size: 32rpx;
}
.oa-settings {
  padding: 0 32rpx 48rpx;
}
</style>
