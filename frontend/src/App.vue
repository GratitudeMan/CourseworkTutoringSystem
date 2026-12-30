<script setup lang="ts">
import { onLaunch } from '@dcloudio/uni-app'
import { getStudentMe } from '@/api/students'
import { hasValidToken } from '@/utils/auth'
import { gateOfficialAccountThenEnter } from '@/utils/officialAccountGate'
import { syncProfileGate } from '@/utils/studentProfile'

function delay(ms: number) {
  return new Promise<void>((resolve) => setTimeout(resolve, ms))
}

onLaunch(async () => {
  // 启动页已是 pages/login：无票时不要再 reLaunch，
  // 否则微信开发者工具易报 routeDone webviewId not found
  if (!hasValidToken()) return

  // 等首屏路由落稳后再跳，避免与登录页 onLoad 抢路由
  await delay(80)
  try {
    const me = await Promise.race([
      getStudentMe().catch(() => null),
      delay(8000).then(() => null),
    ])
    if (!me) return
    const next = syncProfileGate(me) ? 'home' : 'onboarding'
    await gateOfficialAccountThenEnter(next)
  } catch {
    // 已在登录页，失败则停留由用户操作
  }
})
</script>

<style>
page {
  background: #f8fafc;
  color: #1e293b;
  font-family: -apple-system, BlinkMacSystemFont, 'PingFang SC', 'Microsoft YaHei', sans-serif;
}
</style>
