import { API_BASE, API_PREFIX } from '@/config'
import { request, ApiError } from '@/utils/request'

export interface ChatMessage {
  id: number
  role: 'user' | 'assistant' | 'system' | string
  content: string
  inputType?: string | null
  createdAt: string
}

export interface ChatSession {
  id: number
  questionId?: number | null
  trainingItemId?: number | null
  status: number
  statusName: string
  roundCount: number
  maxRounds: number
  remainingRounds: number
  questionBrief: string
  messages: ChatMessage[]
}

export interface SendChatResult {
  messageId: number
  role: string
  content: string
  roundCount: number
  remainingRounds: number
  userContent?: string | null
  llmProvider?: string | null
  usedFallback?: boolean
}

export function createChatSession(opts: { questionId?: number; trainingItemId?: number }) {
  return request<ChatSession>({
    url: '/chat/sessions',
    method: 'POST',
    data: {
      questionId: opts.questionId || null,
      trainingItemId: opts.trainingItemId || null,
    },
  })
}

export function getChatSession(id: number) {
  return request<ChatSession>({ url: `/chat/sessions/${id}` })
}

export function sendChatText(sessionId: number, content: string, inputType = 'text') {
  return request<SendChatResult>({
    url: `/chat/sessions/${sessionId}/messages`,
    method: 'POST',
    data: { content, inputType },
    // 平台兜底轮询可能到 90s+，勿用默认 20s
    timeout: 120000,
  })
}

/** Upload recorded audio; optional browser transcript for when server STT is mock */
export function sendChatVoice(
  sessionId: number,
  filePath: string,
  transcript?: string,
): Promise<SendChatResult> {
  return new Promise((resolve, reject) => {
    uni.uploadFile({
      url: `${API_BASE}${API_PREFIX}/chat/sessions/${sessionId}/messages/voice`,
      filePath,
      name: 'file',
      formData: transcript ? { transcript } : undefined,
      success: (res) => {
        if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
          try {
            resolve(JSON.parse(res.data as string) as SendChatResult)
          } catch {
            reject(new ApiError('语音响应解析失败'))
          }
          return
        }
        let msg = res.data as string
        try {
          const j = JSON.parse(msg)
          msg = j.detail || j.title || msg
        } catch {
          /* ignore */
        }
        reject(new ApiError(msg || '语音发送失败', res.statusCode))
      },
      fail: (err) => reject(new ApiError(err.errMsg || '语音上传失败')),
    })
  })
}
