export interface LoginUser {
  id: number
  nickName?: string | null
  hasStudent: boolean
  studentId: number
  avatarUrl?: string | null
  phone?: string | null
  userName?: string | null
  email?: string | null
  /** 是否已设置登录密码（手机号/邮箱+密码登录） */
  hasPassword?: boolean
  /** 是否已关注关联公众号 */
  followedOfficialAccount?: boolean
}

export interface LoginResponse {
  token: string
  expiresIn: number
  user: LoginUser
}
