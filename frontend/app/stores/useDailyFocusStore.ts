import { defineStore } from 'pinia'
import { ref } from 'vue'
import { useApiClient } from '~/composables/useApiClient'
import { useAuthStore } from '~/stores/useAuthStore'
import { useToast } from '~/composables/useToast'
import { useApiError } from '~/composables/useApiError'

export interface InterviewQuestion {
  id: string
  questionText: string
  options: string[]
  correctOptionIndex?: number
  explanationMarkdown?: string
  expectedKeyPoints: string[]
  modelAnswerMarkdown: string
  difficulty: number
}

export interface DocumentChunk {
  id: string
  chunkOrder: number
  chapterTitle: string
  originalTextMarkdown: string
  summaryMarkdown: string
  keyTakeaways: string[]
  language: string
  estimatedReadMinutes: number
  isAiFormatted?: boolean
}

export type DrillStatus = 'Pending' | 'Submitted' | 'Reviewed' | 'Skipped' | 0 | 1 | 2 | 3

export interface DailyDrill {
  id: string
  scheduledDate: string
  status: DrillStatus // 0=Pending, 1=Submitted, 2=Reviewed
  selectedOptionIndex?: number
  isCorrect?: boolean
  score?: number
  attemptCount: number
  submittedAt?: string
}

export interface PacerBookSummary {
  id: string
  title: string
  progressPercentage: number
  totalChunks: number
  currentChunkOrder: number
  isActive: boolean
}

export interface PacerInfo {
  bookId: string
  bookTitle: string
  chapterTitle: string
  currentChunkOrder: number
  totalChunks: number
  progressPercentage: number
  hasPrevious: boolean
  hasNext: boolean
  availableBooks: PacerBookSummary[]
}

export interface TodayFocusResponse {
  question: InterviewQuestion
  documentChunk?: DocumentChunk
  drill: DailyDrill
  currentStreak: number
  longestStreak: number
  freezeCreditsRemaining: number
  pacer?: PacerInfo
  isGeneratingQuestion?: boolean
  hasActiveBook?: boolean
}

export const useDailyFocusStore = defineStore('dailyFocus', () => {
  const auth = useAuthStore()
  const data = ref<TodayFocusResponse | null>(null)
  const isLoading = ref(false)
  const isSubmitting = ref(false)
  const isSwitchingBook = ref(false)
  const isGeneratingQuestion = ref(false)
  const error = ref<string | null>(null)
  const { formatError } = useApiError()
  const inFlightFocusRequests = new Map<string, Promise<TodayFocusResponse | undefined>>()

  function fetchTodayFocus(
    params?: { bookId?: string; chunkOrder?: number; date?: string; locale?: string } | string,
    legacyDate?: string,
    legacyLocale: string = 'en'
  ): Promise<TodayFocusResponse | undefined> {
    let bookId: string | undefined
    let chunkOrder: number | undefined
    let date: string | undefined
    let locale: string

    if (typeof params === 'string') {
      bookId = params
      date = legacyDate
      locale = legacyLocale
    } else if (params && typeof params === 'object') {
      bookId = params.bookId
      chunkOrder = params.chunkOrder
      date = params.date
      locale = params.locale ?? 'en'
    } else {
      date = legacyDate
      locale = legacyLocale
    }

    const query = new URLSearchParams()
    if (bookId) query.append('bookId', bookId)
    if (chunkOrder !== undefined && chunkOrder !== null) query.append('chunkOrder', chunkOrder.toString())
    if (date) query.append('date', date)
    if (locale) query.append('locale', locale)

    const requestKey = `${auth.sessionGeneration}:${query.toString()}`
    const existingRequest = inFlightFocusRequests.get(requestKey)
    if (existingRequest) {
      return existingRequest
    }

    const requestGeneration = auth.sessionGeneration
    isLoading.value = true
    error.value = null
    const requestRef: { current?: Promise<TodayFocusResponse | undefined> } = {}
    const request = (async () => {
      try {
        const api = useApiClient()
        const res = await api.get<TodayFocusResponse>(`/api/v1/daily/today?${query.toString()}`)
        if (requestGeneration !== auth.sessionGeneration) return undefined
        if (res?.drill && typeof res.drill.status === 'string') {
          const statusStr = res.drill.status.toLowerCase()
          if (statusStr === 'reviewed') res.drill.status = 2
          else if (statusStr === 'submitted') res.drill.status = 1
          else if (statusStr === 'skipped') res.drill.status = 3
          else res.drill.status = 0
        }
        data.value = res
        isGeneratingQuestion.value = res.isGeneratingQuestion ?? false

        if (res.isGeneratingQuestion && res.documentChunk?.id) {
          fetchChunkChallenge(res.documentChunk.id)
        }

        return res
      } catch (err: unknown) {
        if (requestGeneration === auth.sessionGeneration) {
          error.value = formatError(err, 'today.error_load_failed')
        }
        return undefined
      } finally {
        if (requestGeneration === auth.sessionGeneration) {
          isLoading.value = false
        }
        if (inFlightFocusRequests.get(requestKey) === requestRef.current) {
          inFlightFocusRequests.delete(requestKey)
        }
      }
    })()

    requestRef.current = request
    inFlightFocusRequests.set(requestKey, request)
    return request
  }

  async function switchBook(bookId: string, locale: string = 'en') {
    isSwitchingBook.value = true
    try {
      const api = useApiClient()
      const pacer = await api.post<PacerInfo>('/api/v1/daily/switch-book', { bookId })
      await fetchTodayFocus({ bookId, chunkOrder: pacer.currentChunkOrder, locale })
      return pacer
    } catch (err: unknown) {
      const toast = useToast()
      toast.error(formatError(err, 'pacer.error_switch_failed'))
      throw err
    } finally {
      isSwitchingBook.value = false
    }
  }

  async function fetchChunkChallenge(chunkId: string) {
    try {
      const api = useApiClient()
      const question = await api.get<InterviewQuestion>(`/api/v1/daily/chunk-challenge/${chunkId}`)
      if (data.value && question && data.value.documentChunk?.id === chunkId) {
        data.value.question = question
        data.value.isGeneratingQuestion = false
        isGeneratingQuestion.value = false
      }
      return question
    } catch {
      isGeneratingQuestion.value = false
    }
  }

  async function submitOption(selectedOptionIndex: number, locale: string = 'en') {
    if (!data.value?.drill) return null

    isSubmitting.value = true
    try {
      const api = useApiClient()
      const res = await api.post<{
        isCorrect: boolean
        selectedOptionIndex: number
        correctOptionIndex: number
        score: number
        explanationMarkdown: string
        currentStreak: number
        longestStreak: number
        totalDrillsCompleted: number
        averageScore: number
      }>(`/api/v1/daily/drills/${data.value.drill.id}/submit`, {
        selectedOptionIndex,
        locale
      })

      if (data.value) {
        data.value.drill.status = 2 // Reviewed
        data.value.drill.selectedOptionIndex = selectedOptionIndex
        data.value.drill.isCorrect = res.isCorrect
        data.value.drill.score = res.score
        data.value.question.correctOptionIndex = res.correctOptionIndex
        data.value.question.explanationMarkdown = res.explanationMarkdown
        data.value.currentStreak = res.currentStreak
        data.value.longestStreak = res.longestStreak
      }

      return res
    } catch (err: unknown) {
      try {
        const toast = useToast()
        toast.error(formatError(err, 'today.error_submit_failed'))
      } catch {
        // ignore
      }
      throw err
    } finally {
      isSubmitting.value = false
    }
  }

  async function explainTerm(term: string, contextLabel: string, context: string, locale: string = 'en') {
    const api = useApiClient()
    return await api.post<{ term: string; explanation: string; locale: string; isFromCache?: boolean }>('/api/v1/daily/explain-term', {
      term,
      contextLabel,
      context,
      locale
    })
  }

  return {
    data,
    isLoading,
    isSubmitting,
    isSwitchingBook,
    isGeneratingQuestion,
    error,
    fetchTodayFocus,
    switchBook,
    fetchChunkChallenge,
    submitOption,
    explainTerm
  }
})
