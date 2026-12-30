import { request } from '@/utils/request'

export interface TrainingOption {
  key: string
  text: string
}

export interface TrainingItem {
  itemId: number
  sortOrder: number
  questionType: number
  questionTypeName: string
  stem: string
  options?: TrainingOption[] | null
  isCorrect?: boolean | null
  answered: boolean
  standardAnswer?: string | null
  explanation?: string | null
  /** 应用题无选项时需拍照上传解题步骤 */
  requiresPhoto?: boolean
  /** 数形结合题：原错题裁剪示意图 */
  cropImageUrl?: string | null
}

export interface TrainingPlan {
  id: number
  homeworkId?: number | null
  title: string
  status: number
  statusName: string
  questionCount: number
  completedCount: number
  targetTypes: string[]
  items: TrainingItem[]
  createdAt: string
  completedAt?: string | null
}

export interface SubmitTrainingAnswerResult {
  itemId: number
  isCorrect: boolean
  standardAnswer?: string | null
  explanation?: string | null
  completedCount: number
  questionCount: number
  planFinished: boolean
}

/** 训练可选题型（不含证明；证明按应用巩固） */
export const TRAIN_TYPE_OPTIONS = [
  { value: 1, label: '选择题' },
  { value: 2, label: '填空题' },
  { value: 3, label: '计算题' },
  { value: 4, label: '应用题' },
] as const

export interface TrainingPlanListItem {
  id: number
  homeworkId?: number | null
  title: string
  status: number
  statusName: string
  questionCount: number
  completedCount: number
  correctCount: number
  targetTypes: string[]
  createdAt: string
  completedAt?: string | null
}

export interface TrainingPlanListResponse {
  items: TrainingPlanListItem[]
  page: number
  pageSize: number
  total: number
}

export function listTrainingPlans(
  statusGroup: 'unfinished' | 'finished' = 'unfinished',
  page = 1,
  pageSize = 20,
) {
  return request<TrainingPlanListResponse>({
    url: `/training-plans?statusGroup=${statusGroup}&page=${page}&pageSize=${pageSize}`,
  })
}

export function abandonTrainingPlan(id: number) {
  return request<TrainingPlan>({
    url: `/training-plans/${id}/abandon`,
    method: 'POST',
  })
}

export interface VariantPrepStatus {
  homeworkId: number
  status: string
  progress: number
  stage?: string | null
  neededCount: number
  readyCount: number
  errorMessage?: string | null
  ready: boolean
}

/** 查询变式题预生成进度（分析完成后后台准备） */
export function getVariantPrepStatus(homeworkId: number) {
  return request<VariantPrepStatus>({
    url: `/training-plans/variant-prep/${homeworkId}`,
  })
}

/** 手动触发预生成入队 */
export function enqueueVariantPrep(homeworkId: number) {
  return request<VariantPrepStatus>({
    url: `/training-plans/variant-prep/${homeworkId}`,
    method: 'POST',
  })
}

export function generateTrainingPlan(
  homeworkId: number,
  options?: {
    /** 指定题型抽题库；fromWrongs 时忽略，改由后端按错因生成变式题 */
    questionTypes?: number[]
    fromWrongs?: boolean
    forceNew?: boolean
  },
) {
  const data: Record<string, unknown> = {
    homeworkId,
    forceNew: options?.forceNew ?? true,
  }
  if (!options?.fromWrongs) {
    data.questionTypes = options?.questionTypes?.length
      ? options.questionTypes
      : [1, 2, 3, 4]
  }
  return request<TrainingPlan>({
    url: '/training-plans/generate',
    method: 'POST',
    data,
  })
}

export function getTrainingPlan(id: number) {
  return request<TrainingPlan>({ url: `/training-plans/${id}` })
}

export function getCurrentTrainingPlan(): Promise<TrainingPlan | null> {
  return request<TrainingPlan>({ url: '/training-plans/current' })
    .then((p) => (p && typeof p === 'object' && 'id' in p ? p : null))
    .catch(() => null)
}

export function submitTrainingAnswer(planId: number, itemId: number, answer: string) {
  return request<SubmitTrainingAnswerResult>({
    url: `/training-plans/${planId}/submit`,
    method: 'POST',
    data: { itemId, answer },
  })
}

export interface BatchTrainingAnswerItem {
  itemId: number
  answer?: string
  imageKeys?: string[]
}

/** 整卷提交：全部做完后一次性判分 */
export function batchSubmitTrainingPlan(planId: number, answers: BatchTrainingAnswerItem[]) {
  return request<TrainingPlan>({
    url: `/training-plans/${planId}/batch-submit`,
    method: 'POST',
    data: { answers },
  })
}

export function completeTrainingPlan(planId: number) {
  return request<TrainingPlan>({
    url: `/training-plans/${planId}/complete`,
    method: 'POST',
  })
}
