import { getStudentMe } from '@/api/students'
import { applyLogin, setLoginMethod, type LoginMethod } from '@/utils/auth'
import type { LoginResponse, LoginUser } from '@/utils/authTypes'
import { gateOfficialAccountThenEnter } from '@/utils/officialAccountGate'
import { syncProfileGate } from '@/utils/studentProfile'

/** 登录成功后跳转：邮箱无手机 → 绑手机 → 设密码 → 关注公众号（如需）→ 进应用 */
export async function completeLogin(res: LoginResponse, method: LoginMethod) {
  applyLogin(res)
  if (method) setLoginMethod(method)
  await continueAfterAuth(res.user)
}

/** 绑手机 / 设密码完成后继续引导 */
export async function continueAfterAuth(user?: LoginUser | null) {
  const phone = String(user?.phone || '').trim()
  const hasPassword = !!user?.hasPassword

  if (!phone) {
    uni.reLaunch({ url: '/pages/bind-phone/index' })
    return
  }

  if (!hasPassword) {
    uni.reLaunch({ url: '/pages/set-password/index' })
    return
  }

  await enterAppAfterAuth(user?.hasStudent)
}

export async function enterAppAfterAuth(hasStudent?: boolean) {
  try {
    let next: 'home' | 'onboarding' = 'home'
    if (hasStudent === false) {
      next = 'onboarding'
    } else {
      const me = await getStudentMe().catch(() => null)
      if (!syncProfileGate(me)) next = 'onboarding'
    }
    await gateOfficialAccountThenEnter(next)
  } catch {
    await gateOfficialAccountThenEnter('onboarding')
  }
}

export function goLoginHub() {
  uni.reLaunch({ url: '/pages/login/index' })
}
