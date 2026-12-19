<script lang="ts">
export interface SeniorityLevelItem {
  id: number
  key: string
  label: string
  desc: string
}

export const seniorityLevels: SeniorityLevelItem[] = [
  { id: 0, key: 'level_fresher', label: 'Foundation', desc: 'Core principles, primary mechanisms & syntax' },
  { id: 1, key: 'level_junior', label: 'Applied', desc: 'Practical execution, common edge cases & patterns' },
  { id: 2, key: 'level_middle', label: 'Advanced', desc: 'Complex trade-offs, architecture & integration' },
  { id: 3, key: 'level_senior', label: 'Mastery', desc: 'Under-the-hood dynamics & high-leverage systems' }
]

const DEFAULT_SENIORITY_LEVEL: SeniorityLevelItem = {
  id: 3,
  key: 'level_senior',
  label: 'Mastery',
  desc: 'Under-the-hood dynamics & high-leverage systems'
}

export function formatSeniorityLevel(level?: string | number): SeniorityLevelItem {
  if (level === undefined || level === null) return DEFAULT_SENIORITY_LEVEL
  if (typeof level === 'number') {
    return seniorityLevels[level] ?? DEFAULT_SENIORITY_LEVEL
  }
  const levelStr = String(level).trim().toLowerCase()
  if (levelStr === 'foundation' || levelStr === 'fresher' || levelStr === '0') return seniorityLevels[0] ?? DEFAULT_SENIORITY_LEVEL
  if (levelStr === 'applied' || levelStr === 'junior' || levelStr === '1') return seniorityLevels[1] ?? DEFAULT_SENIORITY_LEVEL
  if (levelStr === 'advanced' || levelStr === 'middle' || levelStr === 'mid' || levelStr === '2') return seniorityLevels[2] ?? DEFAULT_SENIORITY_LEVEL
  if (levelStr === 'mastery' || levelStr === 'senior' || levelStr === '3') return seniorityLevels[3] ?? DEFAULT_SENIORITY_LEVEL
  return DEFAULT_SENIORITY_LEVEL
}
</script>

<script setup lang="ts">
import { ref, shallowRef, onMounted, computed, watch, onUnmounted } from 'vue'
import { useEventListener } from '@vueuse/core'
import {
  HelpCircle,
  Sparkles,
  RotateCcw,
  BarChart3,
  CheckCircle2,
  XCircle,
  ArrowRight,
  ArrowLeft,
  Flame,
  Award,
  BookOpen,
  Loader2,
  TrendingUp,
  Target,
  Check,
  AlertCircle,
  Swords,
  Key,
  Clock,
  SlidersHorizontal
} from 'lucide-vue-next'
import { useReviewStore } from '~/stores/useReviewStore'
import { useInterviewQuizStore } from '~/stores/useInterviewQuizStore'
import { useAuthStore } from '~/stores/useAuthStore'
import { useProfileStore } from '~/stores/useProfileStore'
import { useLibraryStore, type BookDetail } from '~/stores/useLibraryStore'
import BasePagination from '~/components/common/BasePagination.vue'
import AppSelect from '~/components/common/AppSelect.vue'
import OptionCard from '~/components/ui/OptionCard.vue'
import { useMarkdownRenderer } from '~/composables/useMarkdownRenderer'
import StudioLayout from '~/components/layout/StudioLayout.vue'
import { useCategoryStore, type CategoryDescriptor } from '~/stores/useCategoryStore'
import { useApiClient } from '~/composables/useApiClient'

const route = useRoute()
const router = useRouter()
const { t, locale } = useI18n()
const authStore = useAuthStore()
const profileStore = useProfileStore()
const quizStore = useInterviewQuizStore()
const libraryStore = useLibraryStore()
const reviewStore = useReviewStore()
const categoryStore = useCategoryStore()
const toast = useToast()
const { formatError } = useApiError()
const apiClient = useApiClient()

const sessionMistakes = computed(() => {
  return quizStore.questions.filter(q => {
    const sub = quizStore.submissions[q.id]
    return sub && !sub.isCorrect
  })
})

const pushedQuestionIds = ref<Set<string>>(new Set())
const pushingQuestionId = ref<string | null>(null)

async function handlePushToReview(questionId: string) {
  pushingQuestionId.value = questionId
  try {
    await reviewStore.createCardFromQuizMistake(questionId)
    pushedQuestionIds.value.add(questionId)
    toast.success(t('quiz.toast_pushed_to_sm2'))
  } catch (err: unknown) {
    toast.error(formatError(err, 'quiz.toast_push_sm2_failed'))
  } finally {
    pushingQuestionId.value = null
  }
}
const { render: renderMarkdownRaw, isHighlighterReady } = useMarkdownRenderer()

function renderMarkdown(raw: string | undefined | null): string {
  if (!raw) return ''
  const clean = raw.replace(/\\n/g, '\n')
  const _ = isHighlighterReady.value
  return renderMarkdownRaw(clean)
}

const selectedOptionIndex = ref<number | null>(null)
const customTopicInput = ref('')
const selectedLevel = ref(3) // 3 = Senior
const selectedCount = ref(5)
const isGrounded = ref(false)
const selectedBookId = ref<string | null>(null)
const selectedCategoryId = ref('')
const sourceBook = shallowRef<BookDetail | null>(null)
const isSourceBookLoading = ref(false)
const sourceBookError = ref<string | null>(null)
let sourceRequest = 0

async function loadSourceBook() {
  const request = ++sourceRequest
  const bookId = authStore.isLoggedIn && isGrounded.value ? selectedBookId.value : null
  sourceBook.value = null
  sourceBookError.value = null
  isSourceBookLoading.value = !!bookId
  if (!bookId) return
  try {
    const result = await apiClient.get<{ book: BookDetail }>(`/api/v1/library/books/${encodeURIComponent(bookId)}`)
    if (request === sourceRequest) sourceBook.value = result.book
  } catch (error: unknown) {
    if (request === sourceRequest) {
      sourceBookError.value = error instanceof Error ? error.message : t('quiz.source_unavailable')
    }
  } finally {
    if (request === sourceRequest) isSourceBookLoading.value = false
  }
}

watch([isGrounded, selectedBookId, () => authStore.sessionGeneration], loadSourceBook, { flush: 'sync' })
const canGenerate = computed(() => !quizStore.isGenerating && !!customTopicInput.value.trim() && (
  isGrounded.value && selectedBookId.value
    ? !!sourceBook.value
    : !categoryStore.error && !!categoryStore.getCategoryById(selectedCategoryId.value)?.isActive
))
const categoryMessage = computed(() => categoryStore.error || !categoryStore.hasLoaded
  ? t('categories.metadataUnavailable')
  : !categoryStore.activeCategories.length ? t('categories.noActiveCategories') : t('categories.selectCategory'))

function categoryLabel(category: CategoryDescriptor) {
  const current = categoryStore.getCategoryById(category.id) ?? category
  return `${categoryStore.getCategoryName(current, locale.value)} · ${current.slug}${current.isActive ? '' : ` · ${t('categories.inactive')}`}`
}
const generationCategoryOptions = computed(() => categoryStore.activeCategories
  .map(category => ({ value: category.id, label: categoryLabel(category) })))
const reviewCategoryOptions = computed(() => [
  { value: '', label: t('insights.all_categories') },
  ...categoryStore.allCategories.map(category => ({ value: category.id, label: categoryLabel(category) }))
])
const reviewLevelOptions = computed(() => [
  { value: -1, label: t('quiz.all_levels') },
  ...seniorityLevels.map(level => ({ value: level.id, label: t(`quiz.${level.key}`) }))
])
const groundedBookOptions = computed(() => {
  const books = sourceBook.value && !libraryStore.books.some(book => book.id === sourceBook.value?.id)
    ? [...libraryStore.books, sourceBook.value]
    : libraryStore.books
  return [
    { value: '', label: t('quiz.any_book_in_library') },
    ...books.map(book => ({ value: book.id, label: book.title }))
  ]
})
const computedQuickTopics = computed(() => [...new Set(
  (libraryStore.books || [])
    .filter(book => !selectedCategoryId.value || book.categoryId === selectedCategoryId.value)
    .map(book => book.title.trim())
    .filter(Boolean)
)].slice(0, 7))

function syncReviewUrl(page: number) {
  router.replace({ query: {
    ...route.query,
    category: undefined,
    tab: 'review',
    page: page > 1 ? String(page) : undefined,
    categoryId: quizStore.reviewCategoryId || undefined,
    level: quizStore.reviewLevel === null ? undefined : String(quizStore.reviewLevel),
    topic: quizStore.reviewTopic || undefined
  } })
}

function handleReviewFilterChange() {
  syncReviewUrl(1)
  quizStore.fetchReviewQueue({ page: 1 })
}

function changeReviewCategory(value: string | number) {
  quizStore.reviewCategoryId = value === '' ? null : String(value)
  handleReviewFilterChange()
}

function changeReviewLevel(value: string | number) {
  quizStore.reviewLevel = Number(value) < 0 ? null : Number(value)
  handleReviewFilterChange()
}

async function loadReviewRoute() {
  const categoryId = typeof route.query.categoryId === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(route.query.categoryId)
    ? route.query.categoryId : null
  const level = typeof route.query.level === 'string' && /^[0-3]$/.test(route.query.level) ? Number(route.query.level) : null
  const topic = typeof route.query.topic === 'string' ? route.query.topic : null
  const page = Math.max(1, Number.parseInt(String(route.query.page || 1), 10) || 1)
  await quizStore.fetchReviewQueue({ categoryId, level, topic, page })
  if (route.query.category !== undefined || (route.query.categoryId && !categoryId)) syncReviewUrl(page)
}

watch(() => route.query, () => {
  if (route.query.tab === 'review') {
    quizStore.activeTab = 'review'
    loadReviewRoute()
  }
})

function onReviewPageChange(newPage: number) {
  syncReviewUrl(newPage)
  quizStore.fetchReviewQueue({ page: newPage, pageSize: quizStore.reviewPageSize })
  if (typeof window !== 'undefined') {
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }
}

function handlePracticeCurrentBatch() {
  quizStore.startReviewSession(quizStore.reviewQueue)
}

async function handlePracticeAllMistakes() {
  try {
    const res = await quizStore.fetchReviewQueue({ page: 1, pageSize: 100 })
    if (!res) return
    let allQuestions = [...res.questions]
    for (let page = 2; page <= quizStore.reviewTotalPages; page++) {
      const batch = await quizStore.fetchReviewQueue({ page, pageSize: 100 })
      if (!batch) return
      allQuestions = [...allQuestions, ...batch.questions]
    }
    if (allQuestions.length > 0) {
      quizStore.startReviewSession(allQuestions)
    } else {
      quizStore.startReviewSession([])
    }
  } catch {
    toast.error(t('quiz.review_queue_failed'))
  }
}
onMounted(async () => {
  if (!authStore.isLoggedIn) {
    return navigateTo({
      path: '/login',
      query: { redirect: '/quiz' }
    })
  }

  await categoryStore.ensureCategories()
  // Pre-fill topic from query param (e.g. from Reader)
  if (route.query.topic) {
    customTopicInput.value = (route.query.topic as string).trim()
  }

  // Pre-fill grounded book mode if query params present
  if (route.query.bookId) {
    selectedBookId.value = route.query.bookId as string
    isGrounded.value = true
  } else if (route.query.grounded === 'true') {
    isGrounded.value = true
  }

  if (route.query.tab === 'review') quizStore.activeTab = 'review'
  libraryStore.fetchBooks().catch((err) => {
    console.warn('Failed to load books for quiz dropdown:', err)
  })
  // Pre-fill level based on user profile if available
  if (profileStore.profile?.targetRole) {
    const roleLower = profileStore.profile.targetRole.toLowerCase()
    if (roleLower.includes('senior') || roleLower.includes('lead') || roleLower.includes('staff')) {
      selectedLevel.value = 3
    } else if (roleLower.includes('middle') || roleLower.includes('mid')) {
      selectedLevel.value = 2
    } else if (roleLower.includes('junior')) {
      selectedLevel.value = 1
    } else {
      selectedLevel.value = 0
    }
  }

  if (route.query.tab === 'review') await loadReviewRoute()
  else await quizStore.fetchReviewQueue()
  await quizStore.fetchStats()
})

const renderedExplanationHtml = computed(() => {
  return renderMarkdown(quizStore.currentSubmission?.explanationMarkdown || quizStore.currentQuestion?.explanationMarkdown)
})

const currentQ = computed(() => quizStore.currentQuestion)
const currentSub = computed(() => quizStore.currentSubmission)

const sessionSeconds = ref(0)
let sessionTimer: ReturnType<typeof setInterval> | null = null

function formatSessionTime(seconds: number) {
  const m = Math.floor(seconds / 60)
  const s = seconds % 60
  return `${m}:${s.toString().padStart(2, '0')}`
}

watch(
  () => quizStore.activeTab,
  (tab) => {
    if (tab === 'arena') {
      if (!sessionTimer) {
        sessionTimer = setInterval(() => {
          sessionSeconds.value++
        }, 1000)
      }
    } else {
      if (sessionTimer) {
        clearInterval(sessionTimer)
        sessionTimer = null
      }
    }
  },
  { immediate: true }
)

onUnmounted(() => {
  sourceRequest++
  if (sessionTimer) {
    clearInterval(sessionTimer)
    sessionTimer = null
  }
})
function handleSelectOption(index: number) {
  if (quizStore.isCurrentAnswered || quizStore.isSubmitting) return
  selectedOptionIndex.value = index
}

async function handleGenerateQuiz(topic?: string) {
  if (quizStore.isGenerating) return
  const chosenTopic = topic || customTopicInput.value
  if (!chosenTopic.trim() || (isGrounded.value && selectedBookId.value
    ? !sourceBook.value
    : !categoryStore.getCategoryById(selectedCategoryId.value)?.isActive || categoryStore.error)) return
  customTopicInput.value = chosenTopic.trim()
  selectedOptionIndex.value = null
  try {
    await quizStore.generateQuiz(
      chosenTopic.trim(),
      selectedLevel.value,
      selectedCount.value,
      sourceBook.value ? null : selectedCategoryId.value,
      locale.value,
      sourceBook.value?.id ?? null,
      isGrounded.value
    )
  } catch {
    // The store reports the failure and refreshes assignment choices; preserve this draft.
  }
}

async function handleSubmitAnswer() {
  if (selectedOptionIndex.value === null || !currentQ.value) return
  await quizStore.submitAnswer(currentQ.value.id, selectedOptionIndex.value)
}

function handleNextQuestion() {
  selectedOptionIndex.value = null
  quizStore.nextQuestion()
}

function handlePrevQuestion() {
  selectedOptionIndex.value = null
  quizStore.prevQuestion()
}

function handleRetryMistakes() {
  const mistakes = quizStore.questions.filter(q => {
    const sub = quizStore.submissions[q.id]
    return sub && !sub.isCorrect
  })
  if (mistakes.length > 0) {
    quizStore.startReviewSession(mistakes)
    selectedOptionIndex.value = null
  } else {
    quizStore.startReviewSession()
    selectedOptionIndex.value = null
  }
}
function handleKeydown(e: KeyboardEvent) {
  if (typeof document !== 'undefined') {
    const activeEl = document.activeElement
    if (activeEl && (activeEl.tagName === 'INPUT' || activeEl.tagName === 'TEXTAREA' || activeEl.getAttribute('contenteditable') === 'true')) {
      return
    }
  }

  if (quizStore.activeTab !== 'arena' || !currentQ.value) return

  if (!quizStore.isCurrentAnswered && !quizStore.isSubmitting) {
    const num = parseInt(e.key, 10)
    if (!isNaN(num) && num >= 1 && num <= (currentQ.value.options?.length || 4)) {
      e.preventDefault()
      handleSelectOption(num - 1)
      return
    }

    const letterKey = e.key.toLowerCase()
    if (['a', 'b', 'c', 'd'].includes(letterKey)) {
      const letterMap: Record<string, number> = { a: 0, b: 1, c: 2, d: 3 }
      const idx = letterMap[letterKey]
      if (idx !== undefined && idx < (currentQ.value.options?.length || 4)) {
        e.preventDefault()
        handleSelectOption(idx)
        return
      }
    }

    if (e.key === 'Enter' && selectedOptionIndex.value !== null) {
      e.preventDefault()
      handleSubmitAnswer()
      return
    }
  } else if (quizStore.isCurrentAnswered) {
    if (e.key === 'Enter' || e.key === ' ' || e.key === 'ArrowRight') {
      e.preventDefault()
      handleNextQuestion()
    }
  }
}
useEventListener(typeof window !== 'undefined' ? window : null, 'keydown', handleKeydown)

function getOptionLetter(idx: number): string {
  return ['A', 'B', 'C', 'D'][idx] || `${idx + 1}`
}


// Readiness Tier Calculation for Bento Hero Card
const readinessInfo = computed(() => {
  const acc = quizStore.stats?.accuracyRate ?? 0
  if (acc >= 75) {
    return {
      labelKey: 'quiz.readiness_ready',
      badgeClass: 'bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20'
    }
  }
  if (acc >= 50) {
    return {
      labelKey: 'quiz.readiness_building',
      badgeClass: 'bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20'
    }
  }
  return {
    labelKey: 'quiz.readiness_starting',
    badgeClass: 'bg-slate-100 dark:bg-white/[0.06] text-slate-700 dark:text-slate-300 border border-slate-200 dark:border-white/[0.08]'
  }
})

// Spaced Mastery Gauge Calculation for Bento Card 2
const masteryRate = computed(() => {
  const total = quizStore.stats?.totalAnswered ?? 0
  const mastered = quizStore.stats?.masteredCount ?? 0
  if (total <= 0) return 0
  const rate = (mastered / total) * 100
  return Math.min(100, Math.max(0, Math.round(rate)))
})

const arcCircumference = 141.37
const strokeDashoffset = computed(() => {
  const percent = masteryRate.value / 100
  return arcCircumference - percent * arcCircumference
})

const masteryTierInfo = computed(() => {
  const rate = masteryRate.value
  if (rate <= 25) {
    return {
      labelKey: 'review.tier_starting',
      badgeClass: 'bg-slate-100 dark:bg-white/[0.06] text-slate-700 dark:text-slate-300 border border-slate-200 dark:border-white/[0.08]',
      arcColor: 'text-slate-300 dark:text-white/[0.12]'
    }
  }
  if (rate <= 50) {
    return {
      labelKey: 'review.tier_building',
      badgeClass: 'bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20',
      arcColor: 'text-amber-500'
    }
  }
  if (rate <= 75) {
    return {
      labelKey: 'review.tier_solid',
      badgeClass: 'bg-sky-500/10 text-sky-600 dark:text-sky-400 border border-sky-500/20',
      arcColor: 'text-sky-500'
    }
  }
  return {
    labelKey: 'review.tier_mastered',
    badgeClass: 'bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20',
    arcColor: 'text-brand-500'
  }
})

// Seniority Progress Bar Styling for Bento Card 3
function getSeniorityColor(levelId: number) {
  switch (levelId) {
    case 0:
      return {
        bar: 'bg-brand-500',
        text: 'text-brand-600 dark:text-brand-400'
      }
    case 1:
      return {
        bar: 'bg-sky-500',
        text: 'text-sky-600 dark:text-sky-400'
      }
    case 2:
      return {
        bar: 'bg-amber-500',
        text: 'text-amber-600 dark:text-amber-400'
      }
    default:
      return {
        bar: 'bg-brand-500',
        text: 'text-brand-600 dark:text-brand-400'
      }
  }
}

// Topic Accuracy Badge Styling for Bento Card 4
function getTopicBadge(rate: number) {
  if (rate >= 80) {
    return {
      class: 'bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20'
    }
  }
  if (rate >= 50) {
    return {
      class: 'bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20'
    }
  }
  return {
    class: 'bg-rose-500/10 text-rose-600 dark:text-rose-400 border border-rose-500/20'
  }
}

defineExpose({
  formatSeniorityLevel,
  seniorityLevels
})
</script>

<template>
  <div class="max-w-6xl mx-auto px-4 sm:px-6 py-6 space-y-6">
    <!-- Header Section -->
    <div class="flex flex-col md:flex-row md:items-center md:justify-between gap-4 border-b border-slate-200 dark:border-white/[0.08] pb-4">
      <div class="flex items-center gap-3">
        <div class="w-10 h-10 rounded-2xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center shrink-0">
          <HelpCircle class="w-5 h-5 sm:w-6 sm:h-6" :stroke-width="1.5" />
        </div>
        <div class="space-y-0.5">
          <h1 class="text-xl sm:text-2xl font-black tracking-tight text-slate-900 dark:text-white">
            {{ $t('quiz.title') }}
          </h1>
          <p class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 font-medium">
            {{ $t('quiz.subtitle') }}
          </p>
        </div>
      </div>

      <!-- Tab Buttons -->
      <div class="flex items-center gap-1.5 p-1 bg-slate-100 dark:bg-canvas-subtle border border-slate-200/80 dark:border-white/[0.08] rounded-2xl shrink-0 overflow-x-auto">
        <button
          data-testid="generate-tab-btn"
          @click="quizStore.activeTab = 'generate'"
          :class="[
            'px-3.5 py-2 rounded-xl text-sm font-semibold transition-colors border whitespace-nowrap shrink-0 flex items-center gap-1.5',
            quizStore.activeTab === 'generate'
              ? 'bg-white dark:bg-white/[0.08] text-brand-600 dark:text-white font-bold shadow-sm border-transparent dark:border-white/[0.06]'
              : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-100'
          ]"
        >
          <SlidersHorizontal class="w-4 h-4" :stroke-width="1.5" />
          {{ $t('quiz.tab_generate') }}
        </button>

        <button
          data-testid="arena-tab-btn"
          @click="quizStore.activeTab = 'arena'"
          :disabled="quizStore.questions.length === 0"
          :class="[
            'px-3.5 py-2 rounded-xl text-sm font-semibold transition-colors border whitespace-nowrap shrink-0 flex items-center gap-1.5',
            quizStore.questions.length === 0 ? 'opacity-40 cursor-not-allowed' : '',
            quizStore.activeTab === 'arena'
              ? 'bg-white dark:bg-white/[0.08] text-brand-600 dark:text-white font-bold shadow-sm border-transparent dark:border-white/[0.06]'
              : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-100'
          ]"
        >
          <Swords class="w-4 h-4" :stroke-width="1.5" />
          {{ $t('quiz.tab_arena') }}
          <span
            v-if="quizStore.questions.length > 0"
            class="px-1.5 py-0.5 rounded-md text-xs font-bold bg-brand-500/15 text-brand-600 dark:text-brand-400 border border-brand-500/20"
          >
            {{ quizStore.currentIndex + 1 }}/{{ quizStore.questions.length }}
          </span>
        </button>

        <button
          data-testid="review-tab-btn"
          @click="quizStore.activeTab = 'review'; quizStore.fetchReviewQueue()"
          :class="[
            'px-3.5 py-2 rounded-xl text-sm font-semibold transition-colors border whitespace-nowrap shrink-0 flex items-center gap-1.5',
            quizStore.activeTab === 'review'
              ? 'bg-white dark:bg-white/[0.08] text-brand-600 dark:text-white font-bold shadow-sm border-transparent dark:border-white/[0.06]'
              : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-100'
          ]"
        >
          <RotateCcw class="w-4 h-4" :stroke-width="1.5" />
          {{ $t('quiz.tab_review_queue') }}
          <span
            v-if="quizStore.reviewTotalCount > 0"
            class="px-1.5 py-0.5 rounded-md text-xs font-bold bg-amber-500/15 text-amber-600 dark:text-amber-400 border border-amber-500/20"
          >
            {{ quizStore.reviewTotalCount }}
          </span>
        </button>

        <button
          data-testid="stats-tab-btn"
          @click="quizStore.activeTab = 'stats'; quizStore.fetchStats()"
          :class="[
            'px-3.5 py-2 rounded-xl text-sm font-semibold transition-colors border whitespace-nowrap shrink-0 flex items-center gap-1.5',
            quizStore.activeTab === 'stats'
              ? 'bg-white dark:bg-white/[0.08] text-brand-600 dark:text-white font-bold shadow-sm border-transparent dark:border-white/[0.06]'
              : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-100'
          ]"
        >
          <BarChart3 class="w-4 h-4" :stroke-width="1.5" />
          {{ $t('quiz.tab_stats') }}
        </button>
      </div>
    </div>

    <!-- TAB 1: GENERATE QUIZ (BENTO STUDIO) -->
    <div
      v-if="quizStore.activeTab === 'generate'"
      :class="[
        'grid grid-cols-1 lg:grid-cols-2 gap-6',
        isGrounded ? 'items-start' : 'items-stretch'
      ]"
    >
      <!-- LEFT BENTO: Topic & Context Hub -->
      <div class="glass-card p-5 sm:p-7 space-y-6 flex flex-col justify-between">
        <div class="space-y-6">
          <div v-if="!isGrounded || !selectedBookId" class="space-y-2">
            <label for="quiz-generation-category-button" class="block text-sm sm:text-base font-bold">{{ $t('categories.selectCategory') }}</label>
            <AppSelect
              id="quiz-generation-category"
              :model-value="selectedCategoryId"
              :options="generationCategoryOptions"
              :placeholder="$t('categories.selectCategory')"
              :aria-label="$t('categories.selectCategory')"
              required
              :invalid="!!selectedCategoryId && !categoryStore.getCategoryById(selectedCategoryId)?.isActive"
              :describedby="categoryStore.error || !categoryStore.activeCategories.length ? 'quiz-category-help' : undefined"
              :disabled="categoryStore.isLoading || !!categoryStore.error"
              data-testid="quiz-category-select"
              @update:model-value="selectedCategoryId = String($event)"
            />
            <p v-if="categoryStore.error || !categoryStore.activeCategories.length" id="quiz-category-help" role="status" class="text-sm text-amber-600 dark:text-amber-400">{{ categoryMessage }}</p>
            <button v-if="categoryStore.error || !categoryStore.activeCategories.length" type="button" class="text-sm underline" @click="categoryStore.fetchCategories(true)">{{ $t('categories.retry') }}</button>
          </div>
          <div v-else class="space-y-2 text-sm sm:text-base">
            <p v-if="isSourceBookLoading" role="status">{{ $t('quiz.source_loading') }}</p>
            <template v-else-if="sourceBookError">
              <p role="alert">{{ sourceBookError }}</p>
              <button type="button" class="underline whitespace-nowrap shrink-0" @click="loadSourceBook">{{ $t('quiz.retry_source') }}</button>
            </template>
            <p v-else-if="sourceBook">{{ categoryLabel(sourceBook.category) }}</p>
          </div>
          <!-- Topic Selection -->
          <div class="space-y-2.5">
            <label class="block text-sm sm:text-base font-bold text-slate-800 dark:text-slate-200">
              {{ $t('quiz.topic_label') }}
            </label>
            <input
              v-model="customTopicInput"
              type="text"
              :placeholder="$t('quiz.topic_placeholder')"
              class="w-full px-4 py-3 rounded-xl border border-slate-300 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle text-slate-900 dark:text-white placeholder-slate-400 focus:outline-none focus:ring-2 focus:ring-brand-500 text-sm sm:text-base transition-all shadow-sm"
              @keyup.enter="handleGenerateQuiz()"
            />

            <!-- Quick Topic Chips -->
            <div class="space-y-2 pt-1">
              <span class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                {{ $t('quiz.quick_topics') }}
              </span>
              <div class="flex flex-wrap gap-2">
                <button
                  v-for="topic in computedQuickTopics"
                  :key="topic"
                  @click="customTopicInput = topic"
                  :class="[
                    'px-3 py-1.5 rounded-lg text-xs sm:text-sm font-medium border transition-colors whitespace-nowrap shrink-0 max-w-[220px] truncate',
                    customTopicInput === topic
                      ? 'border-brand-500 bg-brand-500/10 text-brand-600 dark:text-brand-300 font-bold shadow-sm'
                      : 'bg-slate-100 dark:bg-white/[0.03] hover:bg-brand-50 dark:hover:bg-white/[0.06] text-slate-700 dark:text-slate-300 hover:text-brand-600 dark:hover:text-brand-300 border-slate-200 dark:border-white/[0.06]'
                  ]"
                  :title="topic"
                >
                  {{ topic }}
                </button>
              </div>
            </div>
          </div>
        </div>

        <!-- Grounded in Book Toggle Card -->
        <div class="p-4 sm:p-5 rounded-2xl border border-slate-200/80 dark:border-white/[0.06] bg-slate-50/70 dark:bg-white/[0.02] space-y-3 mt-4">
          <div class="flex items-center justify-between gap-3">
            <div class="flex items-center gap-3">
              <div class="w-8 h-8 rounded-xl bg-brand-500/10 dark:bg-brand-500/20 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center shrink-0">
                <BookOpen class="w-4 h-4" :stroke-width="1.5" />
              </div>
              <div>
                <span class="text-sm sm:text-base font-bold text-slate-900 dark:text-white block">
                  {{ $t('quiz.grounded_toggle') }}
                </span>
                <span class="text-xs text-slate-500 dark:text-slate-400">
                  {{ $t('quiz.grounded_desc') }}
                </span>
              </div>
            </div>
            <button
              type="button"
              role="switch"
              :aria-checked="isGrounded"
              :aria-label="$t('quiz.grounded_toggle')"
              @click="isGrounded = !isGrounded"
              :class="[
                'relative inline-flex h-6 w-11 shrink-0 cursor-pointer rounded-full border-2 transition-colors duration-200 ease-in-out focus:outline-none focus:ring-2 focus:ring-brand-500',
                isGrounded
                  ? 'bg-brand-600 border-brand-600'
                  : 'bg-slate-300 border-slate-300 dark:bg-white/[0.12] dark:border-white/20'
              ]"
            >
              <span
                :class="[
                  'pointer-events-none inline-block h-5 w-5 transform rounded-full bg-white shadow-sm ring-0 transition duration-200 ease-in-out',
                  isGrounded ? 'translate-x-5' : 'translate-x-0'
                ]"
              />
            </button>
          </div>

          <!-- Select Book dropdown when Grounded is active -->
          <div v-if="isGrounded" class="pt-3 border-t border-slate-200/80 dark:border-white/[0.06] space-y-1.5">
            <label class="block text-xs font-bold text-slate-600 dark:text-slate-400">
              {{ $t('quiz.select_book') }}
            </label>
            <AppSelect
              v-model="selectedBookId"
              :options="groundedBookOptions"
              :icon="BookOpen"
              :aria-label="$t('quiz.select_book')"
            />
          </div>
        </div>
      </div>

      <!-- RIGHT BENTO: Seniority & Generation Controls -->
      <div class="glass-card p-5 sm:p-7 space-y-6">
        <div class="space-y-6">
          <!-- Level Picker (Purely Typographic, 2x2 Grid, No Emojis/Icons) -->
          <div class="space-y-2.5">
            <label class="block text-sm sm:text-base font-bold text-slate-800 dark:text-slate-200">
              {{ $t('quiz.level_label') }}
            </label>
            <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <button
                v-for="lvl in seniorityLevels"
                :key="lvl.id"
                @click="selectedLevel = lvl.id"
                :class="[
                  'p-3.5 sm:p-4 rounded-xl border text-left transition-all relative flex flex-col justify-between',
                  selectedLevel === lvl.id
                    ? 'border-brand-500 bg-brand-500/10 text-brand-900 dark:text-white ring-1 ring-brand-500/30 shadow-sm'
                    : 'border-slate-200/80 dark:border-white/[0.06] bg-white/60 dark:bg-white/[0.02] hover:border-slate-300 dark:hover:border-white/[0.15]'
                ]"
              >
                <div class="mb-1.5">
                  <span class="font-bold text-sm sm:text-base text-slate-900 dark:text-white truncate block">{{ $t(`quiz.${lvl.key}`) }}</span>
                </div>
                <p class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 font-normal leading-relaxed">
                  {{ lvl.desc }}
                </p>
              </button>
            </div>
          </div>

          <!-- Question Count (3-Tier Segmented Pill Container) -->
          <div class="space-y-2.5">
            <label class="block text-sm sm:text-base font-bold text-slate-800 dark:text-slate-200">
              {{ $t('quiz.count_label') }}
            </label>
            <div class="flex items-center p-1 rounded-xl bg-slate-100 dark:bg-canvas-subtle border border-slate-200/80 dark:border-white/[0.08]">
              <button
                @click="selectedCount = 3"
                :class="[
                  'flex-1 py-2 px-2.5 rounded-lg text-xs sm:text-sm font-semibold transition-all text-center whitespace-nowrap shrink-0',
                  selectedCount === 3
                    ? 'bg-brand-600 text-white font-bold shadow-sm'
                    : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white'
                ]"
              >
                {{ $t('quiz.count_3') }}
              </button>
              <button
                @click="selectedCount = 5"
                :class="[
                  'flex-1 py-2 px-2.5 rounded-lg text-xs sm:text-sm font-semibold transition-all text-center whitespace-nowrap shrink-0',
                  selectedCount === 5
                    ? 'bg-brand-600 text-white font-bold shadow-sm'
                    : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white'
                ]"
              >
                {{ $t('quiz.count_5') }}
              </button>
              <button
                @click="selectedCount = 10"
                :class="[
                  'flex-1 py-2 px-2.5 rounded-lg text-xs sm:text-sm font-semibold transition-all text-center whitespace-nowrap shrink-0',
                  selectedCount === 10
                    ? 'bg-brand-600 text-white font-bold shadow-sm'
                    : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white'
                ]"
              >
                {{ $t('quiz.count_10') }}
              </button>
            </div>
          </div>
        </div>

        <!-- Generate Button -->
        <div class="pt-2">
          <button
            data-testid="generate-quiz-btn"
            @click="handleGenerateQuiz()"
            :disabled="!canGenerate"
            class="w-full px-6 py-3.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white font-bold text-sm sm:text-base shadow-md shadow-brand-500/20 disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2.5 transition-all cursor-pointer whitespace-nowrap shrink-0"
          >
            <Loader2 v-if="quizStore.isGenerating" class="w-5 h-5 animate-spin shrink-0" :stroke-width="1.5" />
            <Sparkles v-else class="w-5 h-5 shrink-0" :stroke-width="1.5" />
            <span>{{ quizStore.isGenerating ? $t('quiz.generating_loader') : $t('quiz.btn_generate') }}</span>
          </button>
        </div>
      </div>
    </div>

    <!-- TAB 2: QUIZ ARENA (STUDIO LAYOUT ARCHETYPE) -->
    <StudioLayout v-if="quizStore.activeTab === 'arena' && currentQ">
      <!-- Header: Breadcrumb & Level Metadata -->
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-2 w-full">
          <div class="flex items-center gap-2.5 min-w-0">
            <span class="px-2.5 py-1 rounded-lg text-xs font-black uppercase tracking-wider bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 shrink-0">
              {{ $t('quiz.question_counter', { current: quizStore.currentIndex + 1, total: quizStore.questions.length }) }}
            </span>
            <h2 class="font-bold text-slate-900 dark:text-white text-sm sm:text-base truncate">
              {{ currentQ.topic }}
              <span class="block text-sm font-normal whitespace-normal">{{ categoryLabel(currentQ.category) }}</span>
            </h2>
          </div>

          <div class="flex items-center gap-2 shrink-0">
            <span class="px-2.5 py-1 rounded-lg text-xs font-bold bg-slate-100 dark:bg-white/[0.04] text-slate-700 dark:text-slate-300 border border-slate-200/60 dark:border-white/[0.06]">
              {{ formatSeniorityLevel(currentQ?.level).label }}
            </span>
            <span
              v-if="currentQ.isMastered"
              class="px-2.5 py-1 rounded-lg text-xs font-bold bg-brand-500/15 text-brand-600 dark:text-brand-400 border border-brand-500/30 flex items-center gap-1"
            >
              <CheckCircle2 class="w-3.5 h-3.5" :stroke-width="1.5" />
              Mastered
            </span>
          </div>
        </div>
      </template>

      <!-- Main Action Stage -->
      <template #main>
        <div class="space-y-5">
          <!-- Question Heading -->
          <div class="space-y-2">
            <div class="flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
              <HelpCircle class="w-3.5 h-3.5 text-brand-500" />
              <span>{{ $t('quiz.choose_optimal_answer') }}</span>
            </div>
            <h1 class="text-base sm:text-lg md:text-xl font-bold text-slate-900 dark:text-white leading-relaxed break-words tracking-tight">
              {{ currentQ.questionText }}
            </h1>
          </div>

          <!-- Options Grid -->
          <div class="grid grid-cols-1 gap-2.5">
            <OptionCard
              v-for="(opt, idx) in currentQ.options"
              :key="idx"
              :letter="getOptionLetter(idx)"
              :text="opt"
              :state="quizStore.isCurrentAnswered ? (idx === currentSub?.correctOptionIndex ? 'correct' : (idx === (selectedOptionIndex ?? currentQ.lastSelectedOptionIndex) && !currentSub?.isCorrect ? 'incorrect' : 'default')) : (selectedOptionIndex === idx ? 'selected' : 'default')"
              :disabled="quizStore.isCurrentAnswered"
              @select="handleSelectOption(idx)"
            />
          </div>

          <!-- Action Row / Submit Button -->
          <div v-if="!quizStore.isCurrentAnswered" class="pt-2 flex items-center justify-between">
            <span class="text-xs text-slate-500 dark:text-slate-400 hidden sm:inline">
              Press <kbd class="px-1.5 py-0.5 rounded bg-slate-200 dark:bg-white/10 font-mono text-xs font-bold">Enter</kbd> to submit
            </span>
            <button
              data-testid="submit-answer-btn"
              @click="handleSubmitAnswer()"
              :disabled="selectedOptionIndex === null || quizStore.isSubmitting"
              class="h-10 px-6 text-sm font-bold rounded-xl bg-brand-600 hover:bg-brand-500 text-white shadow-md shadow-brand-500/20 disabled:opacity-40 disabled:cursor-not-allowed flex items-center gap-2 transition-all whitespace-nowrap shrink-0 cursor-pointer ml-auto"
            >
              <Loader2 v-if="quizStore.isSubmitting" class="w-4 h-4 animate-spin" />
              <Check v-else class="w-4 h-4" :stroke-width="2.5" />
              <span>{{ quizStore.isSubmitting ? $t('quiz.submitting_loader') : $t('quiz.btn_submit_choice') }}</span>
            </button>
          </div>

          <!-- Explanation & Feedback (Shown after submitting) -->
          <div v-if="quizStore.isCurrentAnswered && currentSub" class="space-y-4 pt-4 border-t border-slate-200/80 dark:border-white/[0.06] animate-in fade-in duration-200">
            <!-- Banner -->
            <div
              :class="[
                'p-4 rounded-xl border flex items-center gap-3',
                currentSub.isCorrect
                  ? 'bg-brand-500/10 border-brand-500/30 text-brand-700 dark:text-brand-300'
                  : 'bg-rose-500/10 border-rose-500/30 text-rose-700 dark:text-rose-300'
              ]"
            >
              <CheckCircle2 v-if="currentSub.isCorrect" class="w-5 h-5 text-brand-500 shrink-0" :stroke-width="1.5" />
              <XCircle v-else class="w-5 h-5 text-rose-500 shrink-0" :stroke-width="1.5" />
              <span class="font-bold text-sm sm:text-base">
                {{ currentSub.isCorrect ? $t('quiz.correct_banner') : $t('quiz.incorrect_banner') }}
              </span>
            </div>

            <!-- Deep-dive Markdown -->
            <div class="bg-slate-50 dark:bg-canvas rounded-xl p-5 border border-slate-200/80 dark:border-white/[0.06] space-y-2">
              <h3 class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                {{ $t('quiz.explanation_header') }}
              </h3>
              <!-- eslint-disable-next-line vue/no-v-html -- Shared renderer disables raw HTML, validates URLs, and uses escaped Shiki/code fences. -->
              <div v-html="renderedExplanationHtml"
                class="prose prose-sm sm:prose-base dark:prose-invert max-w-none text-slate-700 dark:text-slate-300 leading-relaxed min-w-0 max-w-full"
              ></div>
            </div>

            <!-- Next / Finish Control -->
            <div class="flex items-center justify-between pt-2">
              <button
                @click="handlePrevQuestion()"
                :disabled="quizStore.currentIndex === 0"
                class="px-4 py-2.5 rounded-xl border border-slate-200 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.04] text-slate-700 dark:text-slate-300 font-semibold text-sm disabled:opacity-30 disabled:cursor-not-allowed flex items-center gap-1.5 transition-all whitespace-nowrap shrink-0 cursor-pointer"
              >
                <ArrowLeft class="w-4 h-4" :stroke-width="1.5" />
                {{ $t('quiz.btn_prev') }}
              </button>

              <button
                @click="handleNextQuestion()"
                class="px-6 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white font-bold text-sm sm:text-base shadow-sm flex items-center gap-2 transition-all whitespace-nowrap shrink-0 cursor-pointer"
              >
                <span>{{ quizStore.isLastQuestion ? $t('quiz.btn_finish') : $t('quiz.btn_next') }}</span>
                <ArrowRight class="w-4 h-4" :stroke-width="1.5" />
              </button>
            </div>
          </div>
        </div>
      </template>

      <!-- Telemetry Dock -->
      <template #dock>
        <div class="space-y-3 sm:space-y-4">
          <!-- 1. Session Score & Progress Card -->
          <div class="rounded-2xl border border-slate-200/80 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle p-4 shadow-sm space-y-2.5">
            <div class="flex items-center justify-between text-xs font-semibold text-slate-500 dark:text-slate-400">
              <span class="flex items-center gap-1.5">
                <Target class="w-3.5 h-3.5 text-brand-500" />
                <span>Session Score</span>
              </span>
              <span class="font-mono text-xs font-bold text-slate-700 dark:text-slate-300">
                {{ quizStore.sessionScore.correct }} / {{ quizStore.questions.length }}
              </span>
            </div>

            <!-- Progress Bar -->
            <div class="w-full h-2 bg-slate-100 dark:bg-white/[0.06] rounded-full overflow-hidden">
              <div
                class="h-full bg-gradient-to-r from-brand-600 to-brand-400 transition-all duration-300"
                :style="{ width: `${quizStore.progressPercentage}%` }"
              ></div>
            </div>

            <div class="flex items-center justify-between text-xs text-slate-400">
              <span>{{ quizStore.currentIndex + 1 }} of {{ quizStore.questions.length }} answered</span>
              <span class="font-mono">{{ quizStore.progressPercentage }}% complete</span>
            </div>

            <!-- Live Session Metrics: Timer & Streak -->
            <div class="grid grid-cols-2 gap-2 pt-2 border-t border-slate-100 dark:border-white/[0.04]">
              <div class="flex items-center gap-1.5 text-xs text-slate-600 dark:text-slate-400">
                <Clock class="w-3.5 h-3.5 text-brand-500 shrink-0" />
                <span class="text-xs text-slate-400">Time:</span>
                <span class="font-mono font-bold text-slate-700 dark:text-slate-300">{{ formatSessionTime(sessionSeconds) }}</span>
              </div>
              <div class="flex items-center gap-1.5 text-xs text-slate-600 dark:text-slate-400">
                <Flame class="w-3.5 h-3.5 text-amber-500 shrink-0" />
                <span class="text-xs text-slate-400">Streak:</span>
                <span class="font-mono font-bold text-slate-700 dark:text-slate-300">{{ profileStore.stats?.currentStreak ?? 0 }}d</span>
              </div>
            </div>
          </div>

          <!-- 2. Question Navigation Matrix -->
          <div class="rounded-2xl border border-slate-200/80 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle p-4 shadow-sm space-y-2.5">
            <div class="flex items-center justify-between text-xs font-semibold text-slate-500 dark:text-slate-400">
              <span class="flex items-center gap-1.5">
                <BarChart3 class="w-3.5 h-3.5 text-brand-500" />
                <span>Question Map</span>
              </span>
              <span class="text-xs font-mono text-slate-400">
                {{ Object.keys(quizStore.submissions).length }}/{{ quizStore.questions.length }} Answered
              </span>
            </div>

            <div class="grid grid-cols-5 gap-2">
              <button
                v-for="(q, idx) in quizStore.questions"
                :key="q.id"
                type="button"
                @click="quizStore.currentIndex = idx; selectedOptionIndex = null"
                :class="[
                  'h-8 rounded-lg flex items-center justify-center text-xs font-mono font-bold border transition-colors cursor-pointer',
                  quizStore.submissions[q.id]?.isCorrect
                    ? 'bg-emerald-500/15 border-emerald-500/30 text-emerald-600 dark:text-emerald-400'
                    : quizStore.submissions[q.id] && !quizStore.submissions[q.id]?.isCorrect
                    ? 'bg-rose-500/15 border-rose-500/30 text-rose-600 dark:text-rose-400'
                    : quizStore.currentIndex === idx
                    ? 'bg-brand-500 text-white border-brand-600 shadow-sm ring-2 ring-brand-500/20'
                    : 'bg-slate-50 dark:bg-white/[0.02] border-slate-200/80 dark:border-white/[0.06] text-slate-400 hover:text-slate-700 dark:hover:text-slate-200'
                ]"
              >
                {{ idx + 1 }}
              </button>
            </div>
          </div>

          <!-- 3. Keyboard Shortcuts Guide -->
          <div class="rounded-2xl border border-slate-200/80 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle p-4 shadow-sm space-y-2">
            <div class="flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
              <Key class="w-3.5 h-3.5 text-brand-500" />
              <span>Keyboard Controls</span>
            </div>
            <div class="space-y-1.5 text-xs text-slate-600 dark:text-slate-400">
              <div class="flex items-center justify-between">
                <span>Select Options</span>
                <span class="font-mono text-xs font-bold px-1.5 py-0.5 rounded bg-slate-100 dark:bg-white/[0.06] border border-slate-200 dark:border-white/[0.08]">1-4 / A-D</span>
              </div>
              <div class="flex items-center justify-between">
                <span>Submit Choice</span>
                <span class="font-mono text-xs font-bold px-1.5 py-0.5 rounded bg-slate-100 dark:bg-white/[0.06] border border-slate-200 dark:border-white/[0.08]">Enter</span>
              </div>
              <div class="flex items-center justify-between">
                <span>Next Question</span>
                <span class="font-mono text-xs font-bold px-1.5 py-0.5 rounded bg-slate-100 dark:bg-white/[0.06] border border-slate-200 dark:border-white/[0.08]">Space</span>
              </div>
            </div>
          </div>
        </div>
      </template>
    </StudioLayout>

    <!-- TAB 3: SESSION SUMMARY -->
    <div v-if="quizStore.activeTab === 'summary'" class="space-y-6">
      <div class="glass-card p-6 sm:p-8 text-center space-y-6">
        <div class="inline-flex p-4 rounded-full bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20">
          <Award class="w-12 h-12" :stroke-width="1.5" />
        </div>

        <div class="space-y-2">
          <h2 class="text-xl sm:text-2xl font-black text-slate-900 dark:text-white">
            {{ $t('quiz.score_title') }}
          </h2>
          <p class="text-sm sm:text-base text-slate-600 dark:text-slate-400">
            {{ $t('quiz.score_subtitle') }}
          </p>
        </div>

        <!-- Score Badge -->
        <div class="inline-block p-6 rounded-2xl bg-slate-50 dark:bg-canvas-subtle border border-slate-200/80 dark:border-white/[0.06]">
          <span class="text-3xl sm:text-4xl font-black text-brand-600 dark:text-brand-400">
            {{ quizStore.sessionScore.correct }} / {{ quizStore.sessionScore.total }}
          </span>
          <p class="text-sm font-bold text-slate-500 mt-1">
            {{ quizStore.sessionScore.percentage }}% {{ $t('quiz.stats_accuracy') }}
          </p>
        </div>

        <!-- Actions -->
        <div class="flex flex-wrap items-center justify-center gap-3 pt-2">
          <button
            @click="handleGenerateQuiz(quizStore.currentTopic)"
            :disabled="quizStore.isGenerating || (!sourceBook && !categoryStore.getCategoryById(selectedCategoryId)?.isActive)"
            class="px-5 py-3 rounded-xl bg-brand-600 hover:bg-brand-500 text-white font-bold text-sm shadow-sm disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2 transition-all whitespace-nowrap shrink-0 cursor-pointer"
          >
            <Loader2 v-if="quizStore.isGenerating" class="w-4 h-4 animate-spin" :stroke-width="1.5" />
            <Sparkles v-else class="w-4 h-4" :stroke-width="1.5" />
            <span>{{ quizStore.isGenerating ? $t('quiz.generating_loader') : $t('quiz.btn_generate_more') }}</span>
          </button>

          <button
            v-if="quizStore.sessionScore.correct < quizStore.sessionScore.total"
            @click="handleRetryMistakes()"
            :disabled="quizStore.isGenerating"
            class="px-5 py-3 rounded-xl bg-amber-500 hover:bg-amber-600 text-white font-bold text-sm shadow-sm disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2 transition-all whitespace-nowrap shrink-0 cursor-pointer"
          >
            <RotateCcw class="w-4 h-4" :stroke-width="1.5" />
            {{ $t('quiz.btn_retry_mistakes', { count: quizStore.sessionScore.total - quizStore.sessionScore.correct }) }}
          </button>

          <button
            @click="quizStore.resetSession()"
            :disabled="quizStore.isGenerating"
            class="px-5 py-3 rounded-xl border border-slate-300 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.04] text-slate-700 dark:text-slate-300 font-bold text-sm disabled:opacity-50 disabled:cursor-not-allowed transition-all whitespace-nowrap shrink-0 cursor-pointer"
          >
            {{ $t('quiz.btn_choose_new') }}
          </button>
        </div>
      </div>
        <!-- Session Mistakes List with Push to SM-2 -->
        <div v-if="sessionMistakes.length > 0" class="text-left pt-6 border-t border-slate-200/80 dark:border-white/[0.06] space-y-3">
          <h3 class="text-sm font-bold text-slate-900 dark:text-white flex items-center gap-2">
            <AlertCircle class="w-4 h-4 text-rose-500" :stroke-width="1.5" />
            <span>{{ $t('quiz.mistakes_to_review') }} ({{ sessionMistakes.length }})</span>
          </h3>
          <div class="space-y-3">
            <div
              v-for="q in sessionMistakes"
              :key="q.id"
              class="p-4 rounded-xl bg-slate-50 dark:bg-canvas-subtle border border-slate-200/80 dark:border-white/[0.06] space-y-2"
            >
              <div class="flex items-center justify-between text-xs">
                <span class="font-bold text-brand-600 dark:text-brand-400">{{ q.topic }}</span>
                <span class="text-rose-500 font-semibold">{{ $t('quiz.incorrect_badge') }}</span>
              </div>
              <p class="text-sm font-bold text-slate-900 dark:text-white">
                {{ q.questionText }}
              </p>
              <div class="flex items-center justify-end pt-1">
                <button
                  @click="handlePushToReview(q.id)"
                  :disabled="pushedQuestionIds.has(q.id) || pushingQuestionId === q.id"
                  class="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-bold transition-all shadow-sm disabled:opacity-60 cursor-pointer"
                  :class="pushedQuestionIds.has(q.id)
                    ? 'bg-brand-50 dark:bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-200 dark:border-brand-500/20'
                    : 'bg-brand-600 hover:bg-brand-500 text-white'"
                >
                  <Check v-if="pushedQuestionIds.has(q.id)" class="w-3.5 h-3.5" />
                  <Loader2 v-else-if="pushingQuestionId === q.id" class="w-3.5 h-3.5 animate-spin" />
                  <RotateCcw v-else class="w-3.5 h-3.5" />
                  <span>{{ pushedQuestionIds.has(q.id) ? $t('quiz.btn_pushed_sm2') : $t('quiz.btn_push_sm2') }}</span>
                </button>
              </div>
            </div>
          </div>
        </div>
    </div>

    <!-- TAB 4: MISTAKE REVIEW QUEUE -->
    <div v-if="quizStore.activeTab === 'review'" class="space-y-6">
      <div class="grid gap-3 sm:grid-cols-3">
        <div class="space-y-2">
          <label for="quiz-review-category-button" class="text-sm font-semibold">{{ $t('categories.selectCategory') }}</label>
          <AppSelect
            id="quiz-review-category"
            :model-value="quizStore.reviewCategoryId ?? ''"
            :options="reviewCategoryOptions"
            :aria-label="$t('categories.selectCategory')"
            data-testid="quiz-review-category-select"
            @update:model-value="changeReviewCategory"
          />
        </div>
        <div class="space-y-2">
          <label for="quiz-review-level-button" class="text-sm font-semibold">{{ $t('quiz.level_label') }}</label>
          <AppSelect
            id="quiz-review-level"
            :model-value="quizStore.reviewLevel ?? -1"
            :options="reviewLevelOptions"
            :aria-label="$t('quiz.level_label')"
            @update:model-value="changeReviewLevel"
          />
        </div>
        <label class="text-sm font-semibold">
          {{ $t('quiz.topic_label') }}
          <input v-model="quizStore.reviewTopic" class="block w-full rounded-xl border p-3 bg-white dark:bg-canvas-subtle" @change="handleReviewFilterChange">
        </label>
      </div>
      <div v-if="quizStore.reviewQueue.length === 0" class="glass-card p-8 text-center space-y-4">
        <div class="inline-flex p-4 rounded-full bg-brand-500/10 text-brand-500 border border-brand-500/20">
          <CheckCircle2 class="w-10 h-10" />
        </div>
        <h3 class="text-lg font-bold text-slate-900 dark:text-white">
          {{ $t('quiz.review_empty_title') }}
        </h3>
        <p class="text-sm text-slate-600 dark:text-slate-400 max-w-md mx-auto">
          {{ $t('quiz.review_empty_desc') }}
        </p>
      </div>

      <div v-else class="space-y-4">
        <!-- Review Header Action -->
        <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <span class="text-sm font-bold text-slate-700 dark:text-slate-300">
            {{ $t('quiz.review_count_badge', { count: quizStore.reviewTotalCount }) }}
          </span>
          <div class="flex items-center gap-2 flex-wrap">
            <button
              @click="handlePracticeCurrentBatch"
              class="px-4 py-2 sm:py-2.5 rounded-xl bg-brand-500/10 hover:bg-brand-500/20 text-brand-700 dark:text-brand-300 border border-brand-500/20 font-bold text-xs sm:text-sm shadow-sm flex items-center gap-1.5 transition-all whitespace-nowrap shrink-0 cursor-pointer"
            >
              <RotateCcw class="w-4 h-4" />
              {{ $t('quiz.practice_current_batch', { count: quizStore.reviewQueue.length }) }}
            </button>
            <button
              @click="handlePracticeAllMistakes"
              class="px-4 py-2 sm:py-2.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white font-bold text-xs sm:text-sm shadow-sm flex items-center gap-1.5 transition-all whitespace-nowrap shrink-0 cursor-pointer"
            >
              <RotateCcw class="w-4 h-4" />
              {{ $t('quiz.practice_all_mistakes', { count: quizStore.reviewTotalCount }) }}
            </button>
          </div>
        </div>

        <!-- Question Cards List -->
        <div class="space-y-3">
          <div
            v-for="q in quizStore.reviewQueue"
            :key="q.id"
            class="glass-card p-5 space-y-2 hover:border-slate-300 dark:hover:border-white/[0.15] transition-all"
          >
            <div class="flex items-center justify-between text-xs">
              <span class="font-bold text-brand-600 dark:text-brand-400">{{ q.topic }}</span>
              <span class="text-rose-500 font-semibold">{{ $t('quiz.incorrect_attempts', { count: q.incorrectCount }) }}</span>
            </div>
            <p class="text-sm text-slate-600 dark:text-slate-300">{{ categoryLabel(q.category) }}</p>
            <p class="text-sm sm:text-base font-bold text-slate-900 dark:text-white line-clamp-2">
              {{ q.questionText }}
            </p>
            <div class="flex items-center justify-end pt-1">
              <button
                @click="handlePushToReview(q.id)"
                :disabled="pushedQuestionIds.has(q.id) || pushingQuestionId === q.id"
                class="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-bold transition-all shadow-sm disabled:opacity-60 cursor-pointer"
                :class="pushedQuestionIds.has(q.id)
                  ? 'bg-brand-50 dark:bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-200 dark:border-brand-500/20'
                  : 'bg-brand-600 hover:bg-brand-500 text-white'"
              >
                <Check v-if="pushedQuestionIds.has(q.id)" class="w-3.5 h-3.5" />
                <Loader2 v-else-if="pushingQuestionId === q.id" class="w-3.5 h-3.5 animate-spin" />
                <RotateCcw v-else class="w-3.5 h-3.5" />
                <span>{{ pushedQuestionIds.has(q.id) ? $t('quiz.btn_pushed_sm2') : $t('quiz.btn_push_sm2') }}</span>
              </button>
            </div>
          </div>
        </div>
        <!-- Pagination -->
        <BasePagination
          :current-page="quizStore.reviewPage"
          :total-pages="quizStore.reviewTotalPages"
          :total-count="quizStore.reviewTotalCount"
          :page-size="quizStore.reviewPageSize"
          show-summary
          @change="onReviewPageChange"
        />
      </div>
    </div>

    <!-- TAB 5: MASTERY STATS -->
    <div v-if="quizStore.activeTab === 'stats' && quizStore.stats" class="space-y-6">
      <!-- 4-Card Bento Grid Dashboard -->
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4 sm:gap-6">
        <!-- Bento Card 1: Hero Performance Card -->
        <div class="glass-card p-5 sm:p-6 flex flex-col justify-between space-y-5">
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2.5">
              <div class="w-8 h-8 rounded-xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center">
                <Target class="w-4 h-4" :stroke-width="1.5" />
              </div>
              <div>
                <h3 class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                  {{ $t('quiz.bento_hero_title') }}
                </h3>
                <p class="text-xs text-slate-500 dark:text-slate-400 font-medium">
                  {{ quizStore.stats.totalAnswered }} {{ $t('quiz.stats_total').toLowerCase() }}
                </p>
              </div>
            </div>

            <!-- Readiness Badge -->
            <span
              :class="[
                'px-2.5 py-1 rounded-full text-xs font-bold border transition-colors whitespace-nowrap shrink-0',
                readinessInfo.badgeClass
              ]"
            >
              {{ $t(readinessInfo.labelKey) }}
            </span>
          </div>

          <div class="flex flex-col sm:flex-row sm:items-end justify-between gap-4 pt-1">
            <div class="space-y-1">
              <span class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                {{ $t('quiz.stats_accuracy') }}
              </span>
              <div class="flex items-baseline gap-2">
                <span class="text-3xl sm:text-4xl font-black text-brand-600 dark:text-brand-400 tracking-tight">
                  {{ quizStore.stats.accuracyRate }}%
                </span>
                <span class="text-xs font-semibold text-slate-500 dark:text-slate-400">
                  ({{ quizStore.stats.masteredCount }}/{{ quizStore.stats.totalAnswered }} {{ $t('quiz.stats_mastered').toLowerCase() }})
                </span>
              </div>
            </div>

            <!-- 1-Click Mistake Review CTA -->
            <button
              @click="quizStore.activeTab = 'review'"
              :disabled="quizStore.stats.reviewQueueCount === 0"
              class="inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-2xl bg-brand-600 hover:bg-brand-500 disabled:opacity-50 disabled:hover:bg-brand-600 text-white font-semibold text-xs sm:text-sm shadow-md shadow-brand-500/20 transition-all active:scale-95 whitespace-nowrap shrink-0 cursor-pointer"
            >
              <RotateCcw class="w-4 h-4" />
              <span>{{ $t('quiz.btn_review_mistakes', { count: quizStore.stats.reviewQueueCount }) }}</span>
            </button>
          </div>
        </div>

        <!-- Bento Card 2: Spaced Mastery Gauge Card -->
        <div class="glass-card text-slate-900 dark:text-white p-5 sm:p-6 flex flex-col justify-between">
          <!-- Header -->
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2.5">
              <div class="w-8 h-8 rounded-xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center">
                <Award class="w-4 h-4" :stroke-width="1.5" />
              </div>
              <div>
                <h3 class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                  {{ $t('quiz.bento_mastery_title') }}
                </h3>
                <p class="text-xs text-slate-500 dark:text-slate-400 font-medium">
                  {{ quizStore.stats.masteredCount }} / {{ quizStore.stats.totalAnswered }} {{ $t('quiz.stats_mastered').toLowerCase() }}
                </p>
              </div>
            </div>

            <!-- Dynamic Proficiency Tier Badge -->
            <span
              :class="[
                'px-2.5 py-1 rounded-full text-xs font-bold border transition-colors whitespace-nowrap shrink-0',
                masteryTierInfo.badgeClass
              ]"
            >
              {{ $t(masteryTierInfo.labelKey) }}
            </span>
          </div>

          <!-- Semi-Circular Radial Arc Gauge -->
          <div class="relative flex flex-col items-center justify-center my-auto pt-3">
            <div class="relative w-40 h-24 flex items-end justify-center">
              <svg
                class="w-full h-full overflow-visible"
                viewBox="0 0 120 70"
                aria-label="Quiz mastery rate gauge"
              >
                <!-- Background Arc (180deg) -->
                <path
                  d="M 15 60 A 45 45 0 0 1 105 60"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="10"
                  stroke-linecap="round"
                  class="text-slate-100 dark:text-white/[0.08]"
                />

                <!-- Foreground Value Arc -->
                <path
                  d="M 15 60 A 45 45 0 0 1 105 60"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="10"
                  stroke-linecap="round"
                  :stroke-dasharray="arcCircumference"
                  :stroke-dashoffset="strokeDashoffset"
                  :class="['transition-all duration-700 ease-out', masteryTierInfo.arcColor]"
                />
              </svg>

              <!-- Center Numerical Label -->
              <div class="absolute inset-x-0 bottom-0 text-center flex flex-col items-center pointer-events-none">
                <span class="text-2xl sm:text-3xl font-black tracking-tight text-slate-900 dark:text-white leading-none">
                  {{ masteryRate }}%
                </span>
              </div>
            </div>
          </div>
        </div>

        <!-- Bento Card 3: Seniority Matrix Card -->
        <div class="glass-card p-5 sm:p-6 space-y-4">
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2.5">
              <div class="w-8 h-8 rounded-xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center">
                <TrendingUp class="w-4 h-4" :stroke-width="1.5" />
              </div>
              <div>
                <h3 class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                  {{ $t('quiz.bento_seniority_title') }}
                </h3>
                <p class="text-xs text-slate-500 dark:text-slate-400 font-medium">
                  {{ $t('quiz.stats_level_breakdown') }}
                </p>
              </div>
            </div>
          </div>

          <div class="space-y-3.5 pt-1">
            <div
              v-for="lvl in quizStore.stats.levelBreakdown"
              :key="String(lvl.level)"
              class="space-y-1.5"
            >
              <div class="flex items-center justify-between text-xs sm:text-sm">
                <div class="flex items-center gap-1.5 min-w-0">
                  <span class="font-bold text-slate-800 dark:text-slate-200 truncate">
                    {{ formatSeniorityLevel(lvl.level).label }}
                  </span>
                  <span class="text-xs text-slate-400 dark:text-slate-500 truncate hidden sm:inline">
                    • {{ formatSeniorityLevel(lvl.level).desc }}
                  </span>
                  <span class="text-xs text-slate-400 dark:text-slate-500 whitespace-nowrap">
                    ({{ lvl.masteredCount }}/{{ lvl.answeredCount }})
                  </span>
                </div>
                <span :class="['font-black whitespace-nowrap shrink-0 ml-2', getSeniorityColor(formatSeniorityLevel(lvl.level).id).text]">
                  {{ lvl.accuracyRate }}%
                </span>
              </div>
              <div class="w-full h-2.5 bg-slate-100 dark:bg-canvas-elevated rounded-full overflow-hidden">
                <div
                  :class="['h-full rounded-full transition-all duration-500', getSeniorityColor(formatSeniorityLevel(lvl.level).id).bar]"
                  :style="{ width: `${lvl.accuracyRate}%` }"
                ></div>
              </div>
            </div>
          </div>
        </div>

        <!-- Bento Card 4: Topic Strengths & Weaknesses Radar Card -->
        <div class="glass-card p-5 sm:p-6 space-y-4">
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2.5">
              <div class="w-8 h-8 rounded-xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center">
                <BarChart3 class="w-4 h-4" :stroke-width="1.5" />
              </div>
              <div>
                <h3 class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                  {{ $t('quiz.bento_topic_title') }}
                </h3>
                <p class="text-xs text-slate-500 dark:text-slate-400 font-medium">
                  {{ quizStore.stats.topicBreakdown?.length || 0 }} {{ $t('insights.all_categories').toLowerCase() }}
                </p>
              </div>
            </div>
          </div>

          <!-- Topic List -->
          <div v-if="quizStore.stats.topicBreakdown?.length" class="space-y-2.5 pt-1 max-h-72 overflow-y-auto pr-1">
            <div
              v-for="topic in quizStore.stats.topicBreakdown"
              :key="topic.topic"
              class="flex items-center justify-between p-2.5 rounded-xl bg-slate-50 dark:bg-canvas-subtle border border-slate-100 dark:border-white/[0.06] gap-2"
            >
              <div class="min-w-0 flex-1">
                <p class="text-xs sm:text-sm font-semibold text-slate-800 dark:text-slate-200 truncate">
                  {{ topic.topic }}
                </p>
                <p class="text-xs text-slate-400 dark:text-slate-500">
                  {{ topic.answeredCount }} {{ $t('quiz.stats_total').toLowerCase() }} • {{ topic.masteredCount }} {{ $t('quiz.stats_mastered').toLowerCase() }}
                </p>
              </div>

              <span
                :class="[
                  'px-2.5 py-1 rounded-full text-xs font-bold border whitespace-nowrap shrink-0',
                  getTopicBadge(topic.accuracyRate).class
                ]"
              >
                {{ topic.accuracyRate }}%
              </span>
            </div>
          </div>

          <div v-else class="text-center py-8 text-slate-400 dark:text-slate-500 text-xs">
            {{ $t('insights.empty_title') }}
          </div>
        </div>
        <div v-if="quizStore.stats.categoryBreakdown?.length" class="glass-card p-5 space-y-3 lg:col-span-2">
          <h3 class="text-sm font-bold">{{ $t('insights.all_categories') }}</h3>
          <div v-for="entry in quizStore.stats.categoryBreakdown" :key="entry.categoryId" class="flex flex-wrap items-center justify-between gap-3 text-sm">
            <span>{{ categoryLabel(entry.category) }}</span>
            <span class="shrink-0">{{ entry.masteredCount }} / {{ entry.answeredCount }} · {{ entry.accuracyRate }}%</span>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
