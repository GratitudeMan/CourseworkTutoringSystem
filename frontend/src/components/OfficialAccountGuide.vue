<template>
  <view v-if="visible" class="oa-card">
    <view class="oa-head">
      <text class="oa-title">{{ headTitle }}</text>
      <text class="oa-sub">{{ headSub }}</text>
    </view>

    <template v-if="!status?.followed">
      <image
        v-if="qrSrc"
        class="oa-qr"
        :src="qrSrc"
        mode="aspectFit"
        show-menu-by-longpress
      />
      <text v-if="qrSrc" class="oa-qr-hint">请长按专属二维码关注（扫本码才会绑定；打开主页关注无法自动识别）</text>

      <button class="oa-btn" :loading="refreshing" @click="onRefresh">
        我已关注，刷新状态
      </button>
      <button class="oa-btn ghost" :loading="opening" @click="openProfile">
        打开公众号主页（不推荐）
      </button>
    </template>

    <template v-else>
      <button class="oa-btn ghost" :loading="refreshing" @click="onRefresh">
        刷新关注状态
      </button>
      <button class="oa-btn ghost" :loading="unfollowing" @click="onConfirmUnfollow">
        我已取消关注
      </button>
    </template>
  </view>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import {
  fetchOfficialAccountStatus,
  refreshOfficialAccountStatus,
  confirmOfficialAccountUnfollowed,
  type OfficialAccountStatus,
} from '@/api/officialAccount'
import { OFFICIAL_ACCOUNT } from '@/config.officialAccount'
import { API_BASE } from '@/config'
import { resolveMediaUrl } from '@/utils/mediaUrl'

const props = withDefaults(
  defineProps<{
    /** 页面显示时自动拉取 */
    autoLoad?: boolean
    /**
     * prompt：未关注才显示（结果页/进度页等）
     * manage：已关注也显示（设置页，便于刷新/取消关注）
     */
    mode?: 'prompt' | 'manage'
  }>(),
  { autoLoad: true, mode: 'prompt' },
)

const emit = defineEmits<{
  change: [followed: boolean]
}>()

const status = ref<OfficialAccountStatus | null>(null)
const opening = ref(false)
const refreshing = ref(false)
const unfollowing = ref(false)

/** 已关注时默认不展示引导；仅 manage 模式保留管理入口 */
const visible = computed(() => {
  if (!status.value?.enabled) return false
  if (props.mode === 'manage') return true
  return !status.value.followed
})

const headTitle = computed(() => {
  if (status.value?.followed) return '公众号关注状态'
  return status.value?.guideTitle || '关注公众号'
})

const headSub = computed(() => {
  if (status.value?.followed) {
    if (status.value.canAutoVerify) {
      return '当前：已关注（已绑定）。取消关注后点「刷新关注状态」即可同步。'
    }
    return '当前：已关注（仅本地记录，未扫专属码）。取消关注后请点「我已取消关注」。'
  }
  return status.value?.guideSubtitle || ''
})

const qrSrc = computed(() => {
  const raw = (status.value?.qrCodeUrl || OFFICIAL_ACCOUNT.qrCodeFallback || '').trim()
  if (!raw) return ''
  if (raw.startsWith('http') || raw.startsWith('data:') || raw.startsWith('/static')) {
    if (raw.startsWith('/static')) {
      return raw
    }
    return resolveMediaUrl(raw) || raw
  }
  const base = (API_BASE || '').replace(/\/$/, '')
  return `${base}${raw.startsWith('/') ? raw : `/${raw}`}`
})

async function load() {
  try {
    status.value = await fetchOfficialAccountStatus()
    emit('change', !!status.value?.followed)
  } catch (e) {
    console.warn('official-account status failed', e)
    status.value = null
  }
}

async function onRefresh() {
  refreshing.value = true
  try {
    const wasFollowed = !!status.value?.followed
    status.value = await refreshOfficialAccountStatus()
    emit('change', !!status.value?.followed)

    if (status.value?.followed) {
      if (wasFollowed && !status.value.canAutoVerify) {
        uni.showToast({
          title: '仍为已关注，若已取关请点「我已取消关注」',
          icon: 'none',
          duration: 2500,
        })
      } else {
        uni.showToast({ title: '已关注', icon: 'success' })
      }
      return
    }

    uni.showToast({
      title: wasFollowed ? '已同步为未关注' : '尚未检测到，请长按专属二维码关注后重试',
      icon: 'none',
      duration: 2500,
    })
  } catch (e: any) {
    try {
      await load()
    } catch {
      /* ignore */
    }
    uni.showToast({ title: e?.message || '刷新失败', icon: 'none' })
  } finally {
    refreshing.value = false
  }
}

async function onConfirmUnfollow() {
  unfollowing.value = true
  try {
    status.value = await confirmOfficialAccountUnfollowed()
    emit('change', !!status.value?.followed)
    if (!status.value?.followed) {
      uni.showToast({ title: '已更新为未关注', icon: 'success' })
    } else {
      uni.showToast({ title: '微信仍显示已关注', icon: 'none' })
    }
  } catch (e: any) {
    uni.showToast({ title: e?.message || '更新失败', icon: 'none' })
  } finally {
    unfollowing.value = false
  }
}

function openProfile() {
  const username = (status.value?.originalId || OFFICIAL_ACCOUNT.originalId || '').trim()
  opening.value = true
  import('@/utils/officialAccountGate')
    .then(({ openOfficialAccountProfilePage }) => openOfficialAccountProfilePage(username))
    .finally(() => {
      opening.value = false
    })
}

onMounted(() => {
  if (props.autoLoad) load()
})

onShow(() => {
  if (props.autoLoad) load()
})

defineExpose({ reload: load })
</script>

<style scoped>
.oa-card {
  margin-top: 24rpx;
  padding: 28rpx 24rpx 24rpx;
  background: #fff;
  border-radius: 20rpx;
  border: 1px solid #d5e0e8;
}
.oa-title {
  display: block;
  font-size: 30rpx;
  font-weight: 700;
  color: #14212b;
}
.oa-sub {
  display: block;
  margin-top: 8rpx;
  font-size: 24rpx;
  color: #5a6b78;
  line-height: 1.45;
}
.oa-qr {
  display: block;
  width: 280rpx;
  height: 280rpx;
  margin: 24rpx auto 8rpx;
  background: #f3f7f9;
  border-radius: 12rpx;
}
.oa-qr-hint {
  display: block;
  text-align: center;
  font-size: 22rpx;
  color: #8a93a3;
  margin-bottom: 16rpx;
}
.oa-btn {
  margin-top: 12rpx;
  background: #0e6b6e;
  color: #fff;
  font-size: 28rpx;
  border-radius: 12rpx;
}
.oa-btn.ghost {
  background: #f3f7f9;
  color: #0e6b6e;
}
.oa-btn::after {
  border: none;
}
</style>
