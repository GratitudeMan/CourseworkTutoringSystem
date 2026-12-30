/**
 * 公众号引导（与后端 WeChat:OfficialAccount 配合）
 * OriginalId 也可只配后端；前端兜底用于 openOfficialAccountProfile。
 */
export const OFFICIAL_ACCOUNT = {
  /** 公众号原始 ID，如 gh_xxxx；空则完全依赖后端 status 接口 */
  originalId: 'gh_000000000000',
  /** 本地静态二维码（后端未返回 QrCodeUrl 时使用） */
  qrCodeFallback: '/static/oa-qrcode.png',
}
