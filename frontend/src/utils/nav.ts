/** 进入首页 Tab（登录/建档完成后） */
export function goHomeTab() {
  uni.switchTab({
    url: '/pages/home/index',
    fail: () => {
      uni.reLaunch({ url: '/pages/home/index' })
    },
  })
}
