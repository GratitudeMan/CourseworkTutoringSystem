<template>
  <view class="page" :style="pagePadStyle">
    <view class="profile-card" :style="profilePadStyle">
      <image v-if="avatarUrl" class="avatar-img" :src="avatarUrl" mode="aspectFill" />
      <view v-else class="avatar">{{ avatarText }}</view>
      <view class="info">
        <text class="name">{{ displayName }}</text>
        <text class="sub">{{ gradeText || '未设置年级' }}</text>
      </view>
    </view>

    <view class="card menu">
      <view
        v-for="(row, idx) in menuRows"
        :key="row.title"
        :class="['row', idx === menuRows.length - 1 ? 'last' : '']"
        @click="row.onClick()"
      >
        <view class="icon-wrap">
          <image class="row-icon" :src="row.icon" mode="aspectFit" />
        </view>
        <text class="title">{{ row.title }}</text>
        <text class="arrow">›</text>
      </view>
    </view>

    <view class="card logout" @click="confirmLogout">
      <view class="icon-wrap danger">
        <image class="row-icon" src="/static/icons/logout.png" mode="aspectFit" />
      </view>
      <text class="title">退出登录</text>
      <text class="arrow">›</text>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { fetchAuthMe } from '@/api/auth'
import { getStudentMe } from '@/api/students'
import {
  getStoredAuthUser,
  goLoginPage,
  hasValidToken,
  logoutToLogin,
  setStoredAuthUser,
} from '@/utils/auth'
import { getCustomNavRightPadding, getCustomNavTopPadding } from '@/utils/safeArea'
import { gradeSemesterLabel } from '@/utils/studentProfile'

const nickName = ref('')
const grade = ref(0)
const semester = ref(0)
const accountNick = ref('')
const avatarUrl = ref('')
const pageTopPx = ref(88)
const profileRightPx = ref(24)

const gradeText = computed(() => gradeSemesterLabel(grade.value, semester.value))
const displayName = computed(
  () => nickName.value || accountNick.value || '未设置昵称',
)
const avatarText = computed(() => {
  const n = displayName.value.trim()
  return n && n !== '未设置昵称' ? n.slice(0, 1) : '我'
})
const pagePadStyle = computed(() => ({
  paddingTop: `${pageTopPx.value}px`,
}))
const profilePadStyle = computed(() => ({
  paddingRight: `${Math.max(28, profileRightPx.value)}px`,
}))

function layoutSafeArea() {
  pageTopPx.value = getCustomNavTopPadding(12)
  profileRightPx.value = getCustomNavRightPadding()
}
const menuRows = [
  {
    title: '孩子档案',
    icon: '/static/icons/profile.png',
    onClick: () => uni.navigateTo({ url: '/pages/onboarding/index?mode=edit' }),
  },
  {
    title: 'AI 模型',
    icon: '/static/icons/cube.png',
    onClick: () => uni.navigateTo({ url: '/pages/settings/llm' }),
  },
  {
    title: '设置',
    icon: '/static/icons/settings.png',
    onClick: () => uni.navigateTo({ url: '/pages/settings/index' }),
  },
  {
    title: '账号与安全',
    icon: '/static/icons/shield.png',
    onClick: () => uni.navigateTo({ url: '/pages/settings/index' }),
  },
]

onShow(async () => {
  layoutSafeArea()
  if (!hasValidToken()) {
    goLoginPage()
    return
  }
  const authUser = getStoredAuthUser()
  accountNick.value = authUser?.nickName?.trim() || ''
  avatarUrl.value = authUser?.avatarUrl?.trim() || ''
  try {
    const authMe = await fetchAuthMe()
    setStoredAuthUser(authMe)
    accountNick.value = authMe.nickName?.trim() || accountNick.value
    avatarUrl.value = authMe.avatarUrl?.trim() || avatarUrl.value
  } catch {
    // cache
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
  }
})

function confirmLogout() {
  uni.showModal({
    title: '退出登录',
    content: '退出后需重新登录，是否继续？',
    confirmText: '退出',
    confirmColor: '#ef4444',
    success: (r) => {
      if (r.confirm) logoutToLogin()
    },
  })
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f5f7fb;
  padding-left: 32rpx;
  padding-right: 32rpx;
  padding-bottom: calc(40rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.profile-card {
  display: flex;
  align-items: center;
  gap: 28rpx;
  background: #fff;
  border-radius: 24rpx;
  padding: 36rpx 28rpx;
  margin-bottom: 24rpx;
  box-shadow: 0 2rpx 16rpx rgba(15, 23, 42, 0.04);
}
.avatar,
.avatar-img {
  width: 112rpx;
  height: 112rpx;
  border-radius: 50%;
  background: #eff6ff;
  flex-shrink: 0;
}
.avatar {
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 44rpx;
  font-weight: 700;
  color: #1677ff;
}
.info {
  flex: 1;
  min-width: 0;
}
.name {
  display: block;
  font-size: 40rpx;
  font-weight: 700;
  color: #111827;
}
.sub {
  display: block;
  margin-top: 10rpx;
  font-size: 26rpx;
  color: #8b95a8;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  box-shadow: 0 2rpx 16rpx rgba(15, 23, 42, 0.04);
  overflow: hidden;
}
.menu {
  margin-bottom: 20rpx;
}
.row,
.logout {
  display: flex;
  align-items: center;
  padding: 28rpx 28rpx;
}
.row {
  border-bottom: 1rpx solid #f0f2f5;
}
.row.last {
  border-bottom: none;
}
.icon-wrap {
  width: 64rpx;
  height: 64rpx;
  border-radius: 18rpx;
  background: #eff6ff;
  display: flex;
  align-items: center;
  justify-content: center;
  margin-right: 20rpx;
  flex-shrink: 0;
}
.icon-wrap.danger {
  background: #fff1f2;
}
.row-icon {
  width: 34rpx;
  height: 34rpx;
}
.title {
  flex: 1;
  font-size: 30rpx;
  font-weight: 500;
  color: #111827;
}
.arrow {
  font-size: 32rpx;
  color: #c5cad3;
  line-height: 1;
}
</style>
