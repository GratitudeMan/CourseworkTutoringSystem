import {
  fetchOfficialAccountStatus,
  refreshOfficialAccountStatus,
  type OfficialAccountStatus,
} from '@/api/officialAccount'
import { OFFICIAL_ACCOUNT } from '@/config.officialAccount'

const RESUME_KEY = 'oa_follow_resume_next'

export type OfficialAccountResumeTarget = 'home' | 'onboarding'

export function setOfficialAccountResume(next: OfficialAccountResumeTarget) {
  try {
    uni.setStorageSync(RESUME_KEY, next)
  } catch {
    /* ignore */
  }
}

export function takeOfficialAccountResume(): OfficialAccountResumeTarget {
  try {
    const v = String(uni.getStorageSync(RESUME_KEY) || '')
    uni.removeStorageSync(RESUME_KEY)
    if (v === 'onboarding') return 'onboarding'
  } catch {
    /* ignore */
  }
  return 'home'
}

export function peekOfficialAccountResume(): OfficialAccountResumeTarget {
  try {
    const v = String(uni.getStorageSync(RESUME_KEY) || '')
    if (v === 'onboarding') return 'onboarding'
  } catch {
    /* ignore */
  }
  return 'home'
}

/** 是否需要引导关注（启用且未关注）；优先 refresh 以同步取关/扫码绑定 */
export async function needFollowOfficialAccount(): Promise<{
  need: boolean
  status: OfficialAccountStatus | null
}> {
  try {
    let status: OfficialAccountStatus | null = null
    try {
      status = await refreshOfficialAccountStatus()
    } catch {
      status = await fetchOfficialAccountStatus()
    }
    const enabled = !!status?.enabled && !!(status.originalId || OFFICIAL_ACCOUNT.originalId)
    const need = enabled && !status.followed
    return { need, status }
  } catch {
    return { need: false, status: null }
  }
}

export async function refreshFollowOfficialAccount(): Promise<OfficialAccountStatus | null> {
  try {
    return await refreshOfficialAccountStatus()
  } catch {
    try {
      return await fetchOfficialAccountStatus()
    } catch {
      return null
    }
  }
}

/** 打开公众号主页；开发者工具不支持时返回 false */
export function openOfficialAccountProfilePage(originalId?: string): Promise<boolean> {
  const username = (originalId || OFFICIAL_ACCOUNT.originalId || '').trim()
  if (!username) {
    uni.showToast({ title: '未配置公众号原始ID', icon: 'none' })
    return Promise.resolve(false)
  }

  return new Promise((resolve) => {
    const wxApi = (globalThis as unknown as { wx?: { openOfficialAccountProfile?: Function } }).wx
    const runner =
      typeof wxApi?.openOfficialAccountProfile === 'function'
        ? wxApi.openOfficialAccountProfile.bind(wxApi)
        : typeof (uni as any).openOfficialAccountProfile === 'function'
          ? (uni as any).openOfficialAccountProfile.bind(uni)
          : null

    if (!runner) {
      uni.showToast({
        title: '请长按二维码关注公众号',
        icon: 'none',
      })
      resolve(false)
      return
    }

    runner({
      username,
      success: () => resolve(true),
      fail: (err: { errMsg?: string }) => {
        const msg = String(err?.errMsg || '')
        if (/开发者工具|不支持此 API|not support/i.test(msg)) {
          uni.showToast({
            title: '模拟器不支持跳转，请长按二维码或用真机',
            icon: 'none',
            duration: 2500,
          })
        } else {
          uni.showToast({ title: '无法打开公众号，请长按二维码关注', icon: 'none' })
        }
        console.warn('openOfficialAccountProfile failed', err)
        resolve(false)
      },
    })
  })
}

export function goAfterOfficialAccountFollow(next?: OfficialAccountResumeTarget) {
  const target = next || takeOfficialAccountResume()
  if (target === 'onboarding') {
    uni.reLaunch({ url: '/pages/onboarding/index' })
    return
  }
  uni.switchTab({
    url: '/pages/home/index',
    fail: () => uni.reLaunch({ url: '/pages/home/index' }),
  })
}

/**
 * 登录后：未关注则进入引导页（会尝试跳转公众号，返回后继续原流程）。
 * 已关注 / 未启用则直接进入 next。
 */
export async function gateOfficialAccountThenEnter(next: OfficialAccountResumeTarget) {
  const { need } = await needFollowOfficialAccount()
  if (!need) {
    goAfterOfficialAccountFollow(next)
    return
  }
  setOfficialAccountResume(next)
  uni.reLaunch({
    url: `/pages/official-account/guide?next=${encodeURIComponent(next)}`,
  })
}
