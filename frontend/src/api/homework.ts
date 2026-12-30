import { request, uploadFile } from '@/utils/request'

export interface HomeworkImageDto {
  ossKey: string
  sortOrder: number
}

export interface CreateHomeworkResponse {
  homeworkId: number
  taskId: number
  status: string
}

export interface TaskStatus {
  taskId: number
  status: 'processing' | 'queued' | 'done' | 'failed' | string
  progress: number
  stage?: string
  homeworkId: number
  errorMessage?: string | null
}

export interface SolutionStep {
  stepNo: number
  title: string
  content: string
  formula?: string | null
}

export interface Solution {
  steps: SolutionStep[]
  explanation: string
  setup?: string | null
  finalFormula?: string | null
  contentFormat?: string
}

export interface QuestionResult {
  id: number
  questionNo: number
  questionType: number
  stem: string
  studentAnswer?: string | null
  standardAnswer?: string | null
  isCorrect?: boolean | null
  judgeMode: number
  diagnosis?: {
    errorType: number
    errorTypeName: string
    summary: string
    confidence?: number
    solution?: Solution | null
  } | null
  solution?: Solution | null
  manualConfirmed?: boolean
  /** 题目示意图裁剪图，如 /uploads/homework/... */
  cropImageUrl?: string | null
}

export interface HomeworkDetail {
  id: number
  title?: string | null
  subject: string
  sourceType: number
  status: string
  totalQuestions: number
  correctCount: number
  wrongCount: number
  submittedAt: string
  completedAt?: string | null
  images: HomeworkImageDto[]
  questions: QuestionResult[]
  errorMessage?: string | null
  stage?: string | null
  taskId?: number | null
}

export interface HomeworkListItem {
  id: number
  title?: string | null
  subject: string
  status: string
  totalQuestions: number
  correctCount: number
  wrongCount: number
  submittedAt: string
  stage?: string | null
  progress?: number
  errorMessage?: string | null
  taskId?: number | null
}

export interface HomeworkListResponse {
  items: HomeworkListItem[]
  page: number
  pageSize: number
  total: number
}

export function listHomeworks(page = 1, pageSize = 20) {
  return request<HomeworkListResponse>({
    url: `/homeworks?page=${page}&pageSize=${pageSize}`,
  })
}

export function uploadHomeworkFile(filePath: string, fileName?: string) {
  return uploadFile(filePath, fileName)
}

export function createHomework(payload: {
  sourceType: number
  title?: string
  subject?: string
  images: HomeworkImageDto[]
}) {
  return request<CreateHomeworkResponse>({
    url: '/homeworks',
    method: 'POST',
    data: payload,
  })
}

export function retryHomework(id: number) {
  return request<CreateHomeworkResponse>({
    url: `/homeworks/${id}/retry`,
    method: 'POST',
  })
}

export function getTaskStatus(taskId: number) {
  return request<TaskStatus>({ url: `/homeworks/tasks/${taskId}` })
}

export function getLatestTaskByHomework(homeworkId: number) {
  return request<TaskStatus>({ url: `/homeworks/${homeworkId}/latest-task` })
}

export function getHomeworkDetail(id: number) {
  return request<HomeworkDetail>({ url: `/homeworks/${id}` })
}

export function deleteHomework(id: number) {
  return request<void>({ url: `/homeworks/${id}`, method: 'DELETE' })
}

export interface AnalysisQuota {
  limit: number
  used: number
  remaining: number
  usageDate: string
  /** 已启用个人大模型：不限次，分析不走平台默认通道 */
  unlimited?: boolean
  personalLlmEnabled?: boolean
}

export function getAnalysisQuota() {
  return request<AnalysisQuota>({ url: '/homeworks/analysis-quota' })
}
