import { request } from '@/utils/request'

export type OfficialAccountStatus = {
  enabled: boolean
  followed: boolean
  originalId: string
  displayName: string
  qrCodeUrl: string
  guideTitle: string
  guideSubtitle: string
  /** 能否向微信主动核验（需公众号密钥 + OA OpenId） */
  canAutoVerify?: boolean
  /** 专属绑定二维码是否生成成功 */
  bindQrReady?: boolean
}

export function fetchOfficialAccountStatus() {
  return request<OfficialAccountStatus>({
    url: '/official-account/status',
    method: 'GET',
  })
}

export function refreshOfficialAccountStatus() {
  return request<OfficialAccountStatus>({
    url: '/official-account/refresh',
    method: 'POST',
    data: {},
  })
}

/** 用户自证已关注（自动核验不可用时） */
export function confirmOfficialAccountFollowed() {
  return request<OfficialAccountStatus>({
    url: '/official-account/confirm',
    method: 'POST',
    data: {},
  })
}

/** 用户自证已取消关注（自证关注无法向微信核验时） */
export function confirmOfficialAccountUnfollowed() {
  return request<OfficialAccountStatus>({
    url: '/official-account/confirm-unfollow',
    method: 'POST',
    data: {},
  })
}
