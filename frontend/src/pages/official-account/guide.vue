<template>
  <view class="page">
    <view class="hero">
      <text class="title">关注公众号</text>
      <text class="desc">请长按下方专属二维码关注。若提示专属码失败，需先在公众号后台把服务器 IP 加入白名单。关注后可收到分析进度与学情提醒。</text>
    </view>

    <view class="card">
      <image
        v-if="qrSrc"
        class="qr"
        :src="qrSrc"
        mode="aspectFit"
        show-menu-by-longpress
      />
      <text class="hint">长按识别二维码关注，完成后点下方「我已关注，继续」</text>

      <button class="btn primary" :loading="checking" @click="checkFollowed">我已关注，继续</button>
      <button class="btn ghost" :loading="opening" @click="openNow">打开公众号主页（不推荐）</button>
      <text class="skip" @click="skipForNow">暂时跳过</text>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad, onShow } from '@dcloudio/uni-app'
import { API_BASE } from '@/config'
import { OFFICIAL_ACCOUNT } from '@/config.officialAccount'
import { confirmOfficialAccountFollowed } from '@/api/officialAccount'
import { resolveMediaUrl } from '@/utils/mediaUrl'
import {
  goAfterOfficialAccountFollow,
  needFollowOfficialAccount,
  openOfficialAccountProfilePage,
  peekOfficialAccountResume,
  refreshFollowOfficialAccount,
  setOfficialAccountResume,
  type OfficialAccountResumeTarget,
} from '@/utils/officialAccountGate'

const nextTarget = ref<OfficialAccountResumeTarget>('home')
const opening = ref(false)
const checking = ref(false)
const qrUrl = ref(OFFICIAL_ACCOUNT.qrCodeFallback)
const originalId = ref(OFFICIAL_ACCOUNT.originalId)

const qrSrc = computed(() => {
  const raw = (qrUrl.value || '').trim()
  if (!raw) return ''
  if (raw.startsWith('/static')) return raw
  if (raw.startsWith('http') || raw.startsWith('data:')) return resolveMediaUrl(raw) || raw
  const base = (API_BASE || '').replace(/\/$/, '')
  return `${base}${raw.startsWith('/') ? raw : `/${raw}`}`
})

onLoad((q) => {
  const n = String(q?.next || '').trim()
  nextTarget.value = n === 'onboarding' ? 'onboarding' : 'home'
  setOfficialAccountResume(nextTarget.value)
})

onShow(async () => {
  await bootstrap()
})

async function bootstrap() {
  const { need, status } = await needFollowOfficialAccount()
  if (status?.qrCodeUrl) qrUrl.value = status.qrCodeUrl
  if (status?.originalId) originalId.value = status.originalId

  // 已关注 / 未启用：立刻离开引导页，不再展示
  if (!need) {
    goAfterOfficialAccountFollow(peekOfficialAccountResume())
    return
  }

  // 从别的页返回时自动刷新一次（专属码扫码关注后会写入 OpenId）
  await silentCheck()
}

async function openNow() {
  opening.value = true
  try {
    await openOfficialAccountProfilePage(originalId.value)
  } finally {
    opening.value = false
  }
}

async function silentCheck() {
  checking.value = true
  try {
    const s = await refreshFollowOfficialAccount()
    if (s?.followed) {
      uni.showToast({ title: '关注成功', icon: 'success' })
      setTimeout(() => goAfterOfficialAccountFollow(nextTarget.value), 400)
    }
    if (s?.qrCodeUrl) qrUrl.value = s.qrCodeUrl
  } finally {
    checking.value = false
  }
}

async function checkFollowed() {
  checking.value = true
  try {
    const s = await refreshFollowOfficialAccount()
    if (s?.qrCodeUrl) qrUrl.value = s.qrCodeUrl
    if (s?.followed) {
      uni.showToast({ title: '关注成功', icon: 'success' })
      setTimeout(() => goAfterOfficialAccountFollow(nextTarget.value), 400)
      return
    }
    // 专属码可用：必须等扫码回调，不能空确认
    if (s?.bindQrReady) {
      uni.showModal({
        title: '尚未检测到关注',
        content: '请长按本页专属二维码关注，等待 2～3 秒后再点继续。',
        showCancel: false,
        confirmText: '知道了',
      })
      return
    }
    // 专属码生成失败（常见：IP 未加白名单）→ 允许临时确认进入
    uni.showModal({
      title: '尚未自动检测到关注',
      content:
        (s?.guideSubtitle || '专属码暂不可用。') +
        ' 若你已关注，可临时确认进入；取消关注后请在设置里点「我已取消关注」。',
      confirmText: '确认关注',
      cancelText: '再等等',
      success: async (res) => {
        if (!res.confirm) return
        try {
          await confirmOfficialAccountFollowed()
          uni.showToast({ title: '已记录关注', icon: 'success' })
          setTimeout(() => goAfterOfficialAccountFollow(nextTarget.value), 400)
        } catch (e: any) {
          uni.showToast({ title: e?.message || '确认失败', icon: 'none' })
        }
      },
    })
  } finally {
    checking.value = false
  }
}

function skipForNow() {
  goAfterOfficialAccountFollow(nextTarget.value)
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  padding: 48rpx 40rpx 80rpx;
  background: #f3f7f9;
  box-sizing: border-box;
}
.hero {
  margin-bottom: 32rpx;
}
.title {
  display: block;
  font-size: 44rpx;
  font-weight: 800;
  color: #14212b;
}
.desc {
  display: block;
  margin-top: 12rpx;
  font-size: 26rpx;
  color: #5a6b78;
  line-height: 1.5;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  padding: 36rpx 28rpx 28rpx;
  border: 1px solid #d5e0e8;
}
.qr {
  display: block;
  width: 320rpx;
  height: 320rpx;
  margin: 0 auto 16rpx;
  background: #f8fafc;
  border-radius: 12rpx;
}
.hint {
  display: block;
  text-align: center;
  font-size: 22rpx;
  color: #8a93a3;
  margin-bottom: 24rpx;
}
.btn {
  margin-top: 16rpx;
  border-radius: 14rpx;
  font-size: 28rpx;
}
.btn.primary {
  background: #0e6b6e;
  color: #fff;
}
.btn.ghost {
  background: #f3f7f9;
  color: #0e6b6e;
}
.btn::after {
  border: none;
}
.skip {
  display: block;
  text-align: center;
  margin-top: 28rpx;
  font-size: 24rpx;
  color: #94a3b8;
}
</style>
