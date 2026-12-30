import { request } from '@/utils/request'

export interface WeakPointDto {
  name: string
  masteryPercent: number
  level: string
}

export interface TrendPointDto {
  dateLabel: string
  date: string
  accuracyPercent: number
  homeworkCount: number
}

export interface ErrorTypeShareDto {
  name: string
  count: number
  percent: number
}

export interface DashboardActivityDto {
  type: string
  title: string
  meta: string
  at: string
  refId?: number | null
  totalQuestions?: number | null
  correctCount?: number | null
  wrongCount?: number | null
  accuracyPercent?: number | null
  highlights?: string[] | null
  subject?: string | null
}

export interface DashboardResponse {
  student: {
    nickName: string
    grade: number
    semester?: number
  }
  thisWeek: {
    weekLabel: string
    weekStart: string
    weekEnd: string
    homeworkCount: number
    wrongCount: number
    trainingCompleted: number
    trainingStarted: number
    trainingCompletionRate: number
    accuracyPercent: number
    totalQuestions: number
    correctCount: number
    subject?: string | null
    weakPoints: string[]
    weakPointDetails: WeakPointDto[]
    accuracyTrend: TrendPointDto[]
    errorTypeShares: ErrorTypeShareDto[]
    summary: string
    recentActivities: DashboardActivityDto[]
  }
}

export interface ActivityListResponse {
  items: DashboardActivityDto[]
  page: number
  pageSize: number
  total: number
}

export function getDashboard(subject?: string) {
  const q =
    subject && subject !== '全部'
      ? `?subject=${encodeURIComponent(subject)}`
      : ''
  return request<DashboardResponse>({ url: `/reports/dashboard${q}` })
}

export function listActivities(page = 1, pageSize = 10) {
  return request<ActivityListResponse>({
    url: `/reports/activities?page=${page}&pageSize=${pageSize}`,
  })
}
