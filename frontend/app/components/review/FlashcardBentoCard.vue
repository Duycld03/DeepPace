<script setup lang="ts">
import { computed } from 'vue'
import { Pencil, RotateCcw, Trash2 } from 'lucide-vue-next'
import type { ReviewCard } from '~/stores/useReviewStore'
import { useMarkdownRenderer } from '~/composables/useMarkdownRenderer'
import { useCategoryStore } from '~/stores/useCategoryStore'

const props = defineProps<{
  card: ReviewCard
}>()

const emit = defineEmits<{
  (e: 'edit', card: ReviewCard): void
  (e: 'reset', card: ReviewCard): void
  (e: 'delete', card: ReviewCard): void
}>()

const { t } = useI18n()
const { locale } = useI18n()
const categoryStore = useCategoryStore()
const categoryLabel = computed(() =>
  categoryStore.getCategoryName(props.card.categoryId, locale.value) ||
  categoryStore.getCategoryName(props.card.category, locale.value) ||
  t('review.unclassified')
)
const { render: renderMarkdown, isHighlighterReady } = useMarkdownRenderer()

const isDueToday = computed(() => {
  if (!props.card.nextReviewDate) return false
  const today = new Date().toISOString().slice(0, 10)
  return props.card.nextReviewDate <= today
})

const isMastered = computed(() => {
  return props.card.status === 2
})

const urgencyBadge = computed(() => {
  if (isDueToday.value) {
    return {
      label: t('review.card_urgency_due'),
      classes: 'bg-rose-500/10 text-rose-500 border-rose-500/20'
    }
  }
  if (isMastered.value) {
    return {
      label: t('review.card_urgency_mastered'),
      classes: 'bg-emerald-500/10 text-emerald-500 border-emerald-500/20'
    }
  }
  return {
    label: t('review.card_urgency_learning'),
    classes: 'bg-amber-500/10 text-amber-500 border-amber-500/20'
  }
})

const hasQuestion = computed(() => {
  return (props.card.frontMarkdown || '').trim().length > 0
})

const renderedQuestion = computed(() => {
  const _ = isHighlighterReady.value
  const content = props.card.frontMarkdown || ''
  return renderMarkdown(content)
})

const plainAnswer = computed(() => {
  const content = props.card.backMarkdown || ''
  return content.replace(/[#*`_~>[\]()]/g, '').trim()
})

const sourceLabel = computed(() => {
  switch (props.card.sourceType) {
    case 1:
    case 'Highlight':
      return t('review.source_highlight')
    case 2:
    case 'QuizMistake':
      return t('review.source_quiz_mistake')
    case 3:
    case 'DocumentChunk':
      return t('review.source_chunk')
    default:
      return t('review.unclassified')
  }
})
</script>

<template>
  <div
    class="p-5 rounded-2xl border border-slate-200/90 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle hover:border-brand-500/40 transition-all h-full flex flex-col justify-between gap-3 shadow-sm hover:shadow-md"
  >
    <!-- Top Header row -->
    <div class="flex flex-col flex-1 gap-2 min-w-0">
      <div class="flex items-center justify-between gap-2 min-w-0">
        <span
          :class="[
            'px-2 py-0.5 rounded text-xs font-mono font-bold whitespace-nowrap shrink-0 border',
            urgencyBadge.classes
          ]"
        >
          {{ urgencyBadge.label }}
        </span>

        <div class="flex items-center gap-1 shrink-0">
          <button
            type="button"
            @click="emit('edit', card)"
            class="p-1 rounded text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 cursor-pointer"
            :title="$t('review.edit_card')"
          >
            <Pencil class="w-3.5 h-3.5" :stroke-width="1.5" />
          </button>
          <button
            type="button"
            @click="emit('reset', card)"
            class="p-1 rounded text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 cursor-pointer"
            :title="$t('review.reset_progress')"
          >
            <RotateCcw class="w-3.5 h-3.5" :stroke-width="1.5" />
          </button>
          <button
            type="button"
            @click="emit('delete', card)"
            class="p-1 rounded text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 cursor-pointer"
            :title="$t('review.delete_card')"
          >
            <Trash2 class="w-3.5 h-3.5" :stroke-width="1.5" />
          </button>
        </div>
      </div>

      <div class="flex items-center justify-between gap-2 min-w-0">
        <span class="text-xs font-semibold text-brand-600 dark:text-brand-400 truncate">{{ categoryLabel }}</span>
        <span class="text-xs font-mono text-slate-400 tabular-nums whitespace-nowrap shrink-0">
          {{ $t('review.card_ef_interval', { ef: (card.easeFactor ?? 2.5).toFixed(2), interval: card.intervalDays ?? 1 }) }}
        </span>
      </div>

      <!-- Middle Body: Question & Answer preview -->
      <div class="min-h-[2.75rem]">
        <h4
          v-if="hasQuestion"
          class="text-sm sm:text-base font-bold text-slate-900 dark:text-white leading-snug line-clamp-2 [&_p]:m-0"
        >
          <!-- eslint-disable-next-line vue/no-v-html -- clientMarkdown disables raw HTML and validates URLs; code fences use Shiki or escaping. -->
          <span v-html="renderedQuestion"></span>
        </h4>
        <h4
          v-else
          class="text-sm sm:text-base font-semibold italic text-slate-400 dark:text-slate-500 leading-snug line-clamp-2"
        >
          {{ $t('review.card_empty_question') }}
        </h4>
      </div>

      <div class="min-h-[2.875rem]">
        <p
          v-if="plainAnswer"
          class="text-sm text-slate-500 dark:text-slate-400 leading-relaxed line-clamp-2"
        >
          {{ plainAnswer }}
        </p>
        <p
          v-else
          class="text-sm italic text-slate-400 dark:text-slate-500 leading-relaxed line-clamp-2"
        >
          {{ $t('review.card_empty_answer') }}
        </p>
      </div>
    </div>

    <!-- Footer row -->
    <div class="flex items-center justify-between gap-2 pt-3 border-t border-slate-100 dark:border-white/[0.06] text-xs">
      <span class="text-slate-400 text-xs truncate max-w-[180px]">
        {{ $t('review.card_source', { source: sourceLabel }) }}
      </span>
      <button
        type="button"
        @click="emit('edit', card)"
        class="text-brand-500 hover:text-brand-400 font-bold text-xs whitespace-nowrap shrink-0 cursor-pointer"
      >
        {{ $t('review.card_details_btn') }}
      </button>
    </div>
  </div>
</template>
