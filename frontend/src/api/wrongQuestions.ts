import { request } from '@/utils/request'
import type { QuestionResult } from '@/api/homework'

export interface WrongQuestionListItem {
  id: number
  questionId: number
  homeworkId: number
  homeworkTitle?: string | null
  subject: string
  questionNo: number
  questionType: number
  questionTypeName: string
  stem: string
  errorType?: number | null
  errorTypeName?: string | null
  diagnosisSummary?: string | null
  reviewStatus: number
  reviewStatusName: string
  nextReviewAt?: string | null
  createdAt: string
}

export interface WrongQuestionListResponse {
  items: WrongQuestionListItem[]
  page: number
  pageSize: number
  total: number
}

export interface WrongQuestionDetail {
  id: number
  reviewStatus: number
  reviewStatusName: string
  nextReviewAt?: string | null
  createdAt: string
  homework: {
    id: number
    title?: string | null
    subject: string
    submittedAt: string
  }
  question: QuestionResult
}

export function listWrongQuestions(params?: {
  page?: number
  pageSize?: number
  reviewStatus?: number
  subject?: string
}) {
  // 微信小程序环境无 URLSearchParams
  const parts = [
    `page=${encodeURIComponent(String(params?.page ?? 1))}`,
    `pageSize=${encodeURIComponent(String(params?.pageSize ?? 20))}`,
  ]
  if (params?.reviewStatus !== undefined) {
    parts.push(`reviewStatus=${encodeURIComponent(String(params.reviewStatus))}`)
  }
  if (params?.subject) {
    parts.push(`subject=${encodeURIComponent(params.subject)}`)
  }
  return request<WrongQuestionListResponse>({
    url: `/wrong-questions?${parts.join('&')}`,
  })
}

export function getWrongQuestionDetail(id: number) {
  return request<WrongQuestionDetail>({ url: `/wrong-questions/${id}` })
}

export function updateWrongReview(id: number, reviewStatus: 1 | 2) {
  return request<{ id: number; reviewStatus: number; reviewStatusName: string }>({
    url: `/wrong-questions/${id}/review`,
    method: 'PUT',
    data: { reviewStatus },
  })
}
