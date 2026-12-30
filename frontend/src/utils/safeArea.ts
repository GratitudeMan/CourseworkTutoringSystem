/** 自定义导航页：避开状态栏与微信右上角胶囊 */

export function getCustomNavTopPadding(extra = 10): number {
  try {
    const sys = uni.getSystemInfoSync()
    const menu = uni.getMenuButtonBoundingClientRect?.()
    const status = Number(sys.statusBarHeight || 20)
    if (menu && menu.bottom) {
      return Math.ceil(menu.bottom + extra)
    }
    return status + 48
  } catch {
    return 88
  }
}

export function getCustomNavRightPadding(min = 12): number {
  try {
    const sys = uni.getSystemInfoSync()
    const menu = uni.getMenuButtonBoundingClientRect?.()
    if (menu && menu.left) {
      return Math.max(min, Math.ceil((sys.windowWidth || 375) - menu.left + 8))
    }
  } catch {
    // ignore
  }
  return 24
}
