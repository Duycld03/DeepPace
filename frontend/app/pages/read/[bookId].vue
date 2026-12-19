<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted, nextTick, watch } from "vue";
import { useEventListener, useTimeoutFn } from "@vueuse/core";
import {
  BookOpen,
  CheckCircle2,
  Clock,
  MessageSquare,
  Copy,
  Highlighter,
  AlertTriangle,
  AlertCircle,
  RefreshCw,
  Loader2,
} from "lucide-vue-next";
import type { BookDetail, ChunkSummary } from "~/stores/useLibraryStore";
import ReaderHeaderBar from "~/components/reader/ReaderHeaderBar.vue";
import ReaderTocSidebar from "~/components/reader/ReaderTocSidebar.vue";
import ReaderNavigationCards from "~/components/reader/ReaderNavigationCards.vue";
import ReaderAudioPlayer from "~/components/reader/ReaderAudioPlayer.vue";
import type { AudioNavigationRequest } from "~/components/reader/ReaderAudioPlayer.vue";
import TermExplainerModal from "~/components/today/TermExplainerModal.vue";
import { extractSurroundingContext } from "~/utils/contextExtractor";

definePageMeta({
  middleware: [
    (to) => {
      if (import.meta.client && !window.crossOriginIsolated) {
        const reloaded = sessionStorage.getItem('reader_isolated_reload');
        if (!reloaded) {
          sessionStorage.setItem('reader_isolated_reload', '1');
          window.location.assign(to.fullPath);
          return abortNavigation();
        }
        sessionStorage.removeItem('reader_isolated_reload');
      } else if (import.meta.client && window.crossOriginIsolated) {
        sessionStorage.removeItem('reader_isolated_reload');
      }
    },
  ],
});

const { t, locale } = useI18n();
const toast = useToast();
const { formatError } = useApiError();
const route = useRoute();
const router = useRouter();
const authStore = useAuthStore();
const focusStore = useDailyFocusStore();
const libraryStore = useLibraryStore();
const notesStore = useNotesStore();
const {
  render: renderMarkdown,
  isHighlighterReady,
} = useMarkdownRenderer();

const bookId = computed(() => {
  const raw = route.params.bookId;
  return (Array.isArray(raw) ? raw[0] : raw) || "";
});
const book = ref<BookDetail | null>(null);
const activeChunkIndex = ref(0);
const isTocOpen = ref(true);
const isMobileTocOpen = ref(false);
const completedSlices = ref<Set<number>>(new Set());

// Floating Selection Toolbar State
const floatingToolbar = ref({
  visible: false,
  x: 0,
  y: 0,
  selectedText: "",
  surroundingContext: "",
});
// Note Popover & Highlight State
const isNotePopoverOpen = ref(false);
const currentHighlightId = ref<string | null>(null);
const isCreatingHighlight = ref(false);
const noteText = ref("");
const tagInput = ref("");
const isSavingNote = ref(false);

// Export State
const isExportingMarkdown = ref(false);

// Typography State & Settings
const {
  fontSizePx,
  lineHeightValue,
  fontFamilyClass,
  readingWidthClass,
} = useReaderTypography();

useEventListener(typeof window !== "undefined" ? window : null, "keydown", handleKeyDown);

function cancelNotePopover() {
  isNotePopoverOpen.value = false;
  currentHighlightId.value = null;
  noteText.value = "";
  tagInput.value = "";
  floatingToolbar.value.visible = false;
}
async function handleSaveNote() {
  if (!floatingToolbar.value.selectedText || !currentChunk.value?.id) return;
  isSavingNote.value = true;
  try {
    const tags = tagInput.value
      .split(",")
      .map((t) => t.trim().replace(/^#/, ""))
      .filter((t) => t.length > 0);

    const note = noteText.value.trim() || undefined;
    const finalTags = tags.length > 0 ? tags : undefined;

    if (currentHighlightId.value) {
      await notesStore.updateHighlight(currentHighlightId.value, {
        note,
        tags: finalTags,
      });
    } else {
      await notesStore.createHighlight({
        documentChunkId: currentChunk.value.id,
        selectedText: floatingToolbar.value.selectedText.trim(),
        note,
        tags: finalTags,
      });
    }

    toast.success(t("reader.toast_note_success"));
    isNotePopoverOpen.value = false;
    currentHighlightId.value = null;
    noteText.value = "";
    tagInput.value = "";
    floatingToolbar.value.visible = false;
  } catch (err: unknown) {
    toast.error(err instanceof Error ? err.message : t("reader.toast_highlight_error"));
  } finally {
    isSavingNote.value = false;
  }
}

async function handleExportMarkdown() {
  if (!book.value?.id) return;
  isExportingMarkdown.value = true;
  try {
    await libraryStore.exportBookMarkdown(book.value.id, book.value.slug);
    toast.success(t("reader.toast_export_success") || "Notes exported successfully!");
  } catch (err: unknown) {
    toast.error(formatError(err instanceof Error && err.message ? err.message : "Failed to export notes."));
  } finally {
    isExportingMarkdown.value = false;
  }
}

// Term Explainer Modal State
const isExplainerOpen = ref(false);
const currentTerm = ref("");
const currentContext = ref("");

const articleScrollContainer = ref<HTMLElement | null>(null);

const loadedSlices = ref<Map<number, ChunkSummary>>(new Map());
const isLoadingSlice = ref(false);

const currentChunk = computed<ChunkSummary | null>(() => {
  if (!book.value?.chunks?.length) return null;
  const basic = book.value.chunks[activeChunkIndex.value];
  if (!basic) return null;
  const cached = loadedSlices.value.get(basic.chunkOrder);
  return cached || basic;
});

async function ensureSliceLoaded(order: number) {
  const cached = loadedSlices.value.get(order);
  if (cached?.originalTextMarkdown) {
    return cached;
  }

  isLoadingSlice.value = true;
  try {
    const slice = await libraryStore.fetchSlice(bookId.value, order);
    if (slice) {
      loadedSlices.value.set(order, slice);
      if (book.value?.chunks) {
        const idx = book.value.chunks.findIndex((c) => c.chunkOrder === order);
        if (idx !== -1) {
          book.value.chunks[idx] = { ...book.value.chunks[idx], ...slice };
        }
      }
      return slice;
    }
  } catch (err) {
    console.warn(`Failed to fetch slice ${order}:`, err);
  } finally {
    isLoadingSlice.value = false;
  }
  return null;
}

const nextChunk = computed<ChunkSummary | null>(() => {
  if (!book.value?.chunks?.length) return null;
  if (activeChunkIndex.value < book.value.chunks.length - 1) {
    return book.value.chunks[activeChunkIndex.value + 1] ?? null;
  }
  return null;
});

const prevChunk = computed<ChunkSummary | null>(() => {
  if (!book.value?.chunks?.length) return null;
  if (activeChunkIndex.value > 0) {
    return book.value.chunks[activeChunkIndex.value - 1] ?? null;
  }
  return null;
});

const hasValidTakeaways = computed(() => {
  if (!currentChunk.value?.keyTakeaways?.length) return false;
  const isDefaultPlaceholder =
    currentChunk.value.keyTakeaways.length === 2 &&
    currentChunk.value.keyTakeaways[0] === "Core Architecture Principle" &&
    currentChunk.value.keyTakeaways[1] === "System Invariant";
  return !isDefaultPlaceholder;
});

const totalChunks = computed(() => book.value?.chunks?.length || 0);
const progressPercentage = computed(() => {
  if (!totalChunks.value) return 0;
  return Math.round(((activeChunkIndex.value + 1) / totalChunks.value) * 100);
});

const renderedMarkdown = computed(() => {
  if (!currentChunk.value?.originalTextMarkdown) return "";
  const _ = isHighlighterReady.value;
  let text = currentChunk.value.originalTextMarkdown;

  // Heading deduplication: suppress redundant initial heading if it matches the current chapterTitle
  if (currentChunk.value.chapterTitle) {
    const titleNorm = currentChunk.value.chapterTitle.trim().toLowerCase();
    const match = text.match(/^\s*#{1,6}\s+([^\n\r]+)/);
    if (match && match[1]) {
      const headingText = match[1].trim().toLowerCase();
      if (
        headingText === titleNorm ||
        titleNorm.includes(headingText) ||
        headingText.includes(titleNorm)
      ) {
        text = text.replace(/^\s*#{1,6}\s+[^\n\r]+(\r?\n)+/, "");
      }
    }
  }

  // Key Takeaways deduplication: suppress trailing Key Takeaways section if structured takeaways are displayed in the callout
  if (hasValidTakeaways.value) {
    text = text.replace(
      /\s*#{1,4}\s+(?:Key\s+Takeaways|Ý\s+chính\s+cốt\s+lõi)\s*(?:\r?\n\s*[-*+]\s+[^\r\n]+)*\s*$/i,
      ""
    );
  }

  return renderMarkdown(text, book.value?.authorOrSourceUrl ?? undefined);
});

onMounted(async () => {
  // Load saved completed slices from localStorage
  try {
    const savedCompleted = localStorage.getItem(
      `deeppace_completed_${bookId.value}`,
    );
    if (savedCompleted) {
      completedSlices.value = new Set(JSON.parse(savedCompleted));
    }
  } catch {
    // ignore
  }

  if (typeof window !== 'undefined' && window.crossOriginIsolated) {
    sessionStorage.removeItem('reader_isolated_reload');
  }

  // Fetch book details
  try {
    const res = await libraryStore.fetchBookById(bookId.value);
    book.value = res;

    // Check URL query param first, then localStorage bookmark
    const querySlice = route.query.slice
      ? parseInt(route.query.slice as string, 10)
      : undefined;
    if (querySlice && querySlice >= 1 && querySlice <= res.chunks.length) {
      activeChunkIndex.value = querySlice - 1;
    } else {
      const savedBookmark = localStorage.getItem(
        `deeppace_bookmark_${bookId.value}`,
      );
      if (savedBookmark) {
        const bookmarkSlice = parseInt(savedBookmark, 10);
        if (bookmarkSlice >= 1 && bookmarkSlice <= res.chunks.length) {
          activeChunkIndex.value = bookmarkSlice - 1;
        }
      }
    }

    markCurrentSliceCompleted();
    const activeOrder = activeChunkIndex.value + 1;
    await ensureSliceLoaded(activeOrder);
    checkAndCurateSlice();
  } catch {
    // handled by store
  }


});

const isCuratingCurrentSlice = ref(false);
const curationError = ref<string | null>(null);
const isViewingRawTemporarily = ref(false);
const prefetchedChunkOrders = ref<Set<number>>(new Set());
const { start: scheduleLookaheadPrefetch, stop: cancelPendingPrefetch } = useTimeoutFn(
  triggerLookaheadPrefetch,
  2500,
  { immediate: false }
);

async function checkAndCurateSlice() {
  const chunk = currentChunk.value;
  if (!chunk) return;

  // If already formatted, schedule lookahead prefetch for next slice and exit
  if (chunk.isAiFormatted) {
    curationError.value = null;
    scheduleLookaheadPrefetch();
    return;
  }

  // If viewing raw temporarily or already curating, skip
  if (isViewingRawTemporarily.value || isCuratingCurrentSlice.value) return;

  isCuratingCurrentSlice.value = true;
  curationError.value = null;

  try {
    const updated = await libraryStore.curateSlice(
      bookId.value,
      chunk.chunkOrder,
    );
    if (updated) {
      loadedSlices.value.set(updated.chunkOrder, updated);
      if (book.value?.chunks) {
        const idx = book.value.chunks.findIndex(
          (c) => c.chunkOrder === updated.chunkOrder,
        );
        if (idx !== -1) {
          book.value.chunks[idx] = updated;
        }
      }
      curationError.value = null;
      scheduleLookaheadPrefetch();
    } else {
      curationError.value = "Failed to curate slice";
    }
  } catch (err: unknown) {
    curationError.value = formatError(err instanceof Error && err.message ? err.message : "Failed to curate slice");
  } finally {
    isCuratingCurrentSlice.value = false;
  }
}

async function retryCurateCurrentSlice() {
  isViewingRawTemporarily.value = false;
  curationError.value = null;
  await checkAndCurateSlice();
}

function handleViewRawTemporarily() {
  isViewingRawTemporarily.value = true;
  curationError.value = null;
}

async function triggerLookaheadPrefetch() {
  if (!book.value?.chunks?.length) return;
  const nextIndex = activeChunkIndex.value + 1;
  if (nextIndex >= book.value.chunks.length) return;

  const nextSlice = book.value.chunks[nextIndex];
  if (
    !nextSlice ||
    prefetchedChunkOrders.value.has(nextSlice.chunkOrder)
  ) {
    return;
  }

  prefetchedChunkOrders.value.add(nextSlice.chunkOrder);
  try {
    let slice = loadedSlices.value.get(nextSlice.chunkOrder);
    if (!slice?.originalTextMarkdown) {
      slice = (await libraryStore.fetchSlice(bookId.value, nextSlice.chunkOrder)) || undefined;
      if (slice) {
        loadedSlices.value.set(nextSlice.chunkOrder, slice);
      }
    }

    if (slice && !slice.isAiFormatted) {
      const updated = await libraryStore.curateSlice(
        bookId.value,
        nextSlice.chunkOrder,
      );
      if (updated) {
        loadedSlices.value.set(nextSlice.chunkOrder, updated);
        if (book.value?.chunks) {
          const idx = book.value.chunks.findIndex(
            (c) => c.chunkOrder === updated.chunkOrder,
          );
          if (idx !== -1) {
            book.value.chunks[idx] = updated;
          }
        }
      }
    }
  } catch {
    prefetchedChunkOrders.value.delete(nextSlice.chunkOrder);
  }
}

watch(activeChunkIndex, async () => {
  cancelPendingPrefetch();
  isViewingRawTemporarily.value = false;
  curationError.value = null;
  const activeOrder = activeChunkIndex.value + 1;
  await ensureSliceLoaded(activeOrder);
  checkAndCurateSlice();
});

watch(() => route.query.slice, (value) => {
  const order = Number.parseInt((Array.isArray(value) ? value[0] : value) || '', 10);
  if (!Number.isInteger(order) || order < 1 || order > totalChunks.value) return;
  if (order - 1 !== activeChunkIndex.value) selectChunk(order - 1);
});

onUnmounted(() => {
  cancelPendingPrefetch();
  if (selectionDebounceTimer) {
    clearTimeout(selectionDebounceTimer);
    selectionDebounceTimer = null;
  }

});

function handleKeyDown(e: KeyboardEvent) {
  if (e.shiftKey && e.key === "ArrowRight") {
    e.preventDefault();
    goToNextSlice();
  } else if (e.shiftKey && e.key === "ArrowLeft") {
    e.preventDefault();
    goToPrevSlice();
  } else if (
    e.key === "Escape" &&
    !isExplainerOpen.value &&
    !isMobileTocOpen.value
  ) {
    router.push("/library");
  }
}

function markCurrentSliceCompleted() {
  if (!currentChunk.value) return;
  completedSlices.value.add(currentChunk.value.chunkOrder);
  try {
    localStorage.setItem(
      `deeppace_completed_${bookId.value}`,
      JSON.stringify(Array.from(completedSlices.value)),
    );
  } catch {
    // ignore
  }
}

function selectChunk(index: number) {
  if (
    index < 0 ||
    !book.value?.chunks?.length ||
    index >= book.value.chunks.length
  )
    return;
  isViewingRawTemporarily.value = false;
  curationError.value = null;
  activeChunkIndex.value = index;
  isMobileTocOpen.value = false;

  const targetChunk = book.value.chunks[index];
  if (!targetChunk) return;
  const chunkOrder = targetChunk.chunkOrder;
  // Save bookmark
  try {
    if (bookId.value) {
      localStorage.setItem(
        `deeppace_bookmark_${bookId.value}`,
        chunkOrder.toString(),
      );
    }
  } catch {
    // ignore
  }

  router.replace({ query: { slice: chunkOrder } });
  markCurrentSliceCompleted();

  // Synchronize reading progress and pacer streak with backend UserBookPacer API
  if (authStore.isAuthenticated && bookId.value) {
    void focusStore
      .fetchTodayFocus({
        bookId: bookId.value,
        chunkOrder,
        locale: locale.value,
      })
      .catch(() => {});
  }

  // Scroll to top
  nextTick(() => {
    if (articleScrollContainer.value) {
      articleScrollContainer.value.scrollTo({ top: 0, behavior: "smooth" });
    }
  });
}

function handleAutoAdvance(navigation: AudioNavigationRequest) {
  void handleSeekSlice('next', navigation);
}

async function handleSeekSlice(direction: 'next' | 'prev', navigation: AudioNavigationRequest) {
  try {
    const sourceBookId = bookId.value;
    const sourceIndex = activeChunkIndex.value;
    const targetIndex = sourceIndex + (direction === 'next' ? 1 : -1);
    const target = book.value?.chunks[targetIndex];
    if (!target || !navigation.isCurrent()) return;

    const slice = await ensureSliceLoaded(target.chunkOrder);
    if (!slice || bookId.value !== sourceBookId || activeChunkIndex.value !== sourceIndex) return;
    if (!navigation.accept(slice.id)) return;
    selectChunk(targetIndex);
    await nextTick();
  } finally {
    navigation.cancel();
  }
}

function goToNextSlice() {
  if (activeChunkIndex.value < totalChunks.value - 1) {
    selectChunk(activeChunkIndex.value + 1);
  }
}

function goToPrevSlice() {
  if (activeChunkIndex.value > 0) {
    selectChunk(activeChunkIndex.value - 1);
  }
}

// Scoped Text Selection Listener with 400ms Debounce
let selectionDebounceTimer: ReturnType<typeof setTimeout> | null = null;

function handleTextSelection() {
  if (isNotePopoverOpen.value) {
    return;
  }
  if (selectionDebounceTimer) {
    clearTimeout(selectionDebounceTimer);
    selectionDebounceTimer = null;
  }

  selectionDebounceTimer = setTimeout(() => {
    if (isNotePopoverOpen.value) return;
    const selection = window.getSelection();
    if (!selection || selection.isCollapsed) {
      floatingToolbar.value.visible = false;
      isNotePopoverOpen.value = false;
      currentHighlightId.value = null;
      return;
    }

    const selectedStr = selection.toString().trim();
    if (selectedStr.length < 2 || selectedStr.length > 500) {
      floatingToolbar.value.visible = false;
      isNotePopoverOpen.value = false;
      currentHighlightId.value = null;
      return;
    }

    const range = selection.getRangeAt(0);
    const rect = range.getBoundingClientRect();
    const surrounding = extractSurroundingContext(selection);

    floatingToolbar.value = {
      visible: true,
      x: Math.max(16, rect.left + rect.width / 2),
      y: Math.max(70, rect.top - 46),
      selectedText: selectedStr,
      surroundingContext: surrounding,
    };
  }, 400);
}

function handleCopySelection() {
  if (!floatingToolbar.value.selectedText) return;
  navigator.clipboard.writeText(floatingToolbar.value.selectedText);
  toast.info(t("reader.toast_copy"));
  floatingToolbar.value.visible = false;
  isNotePopoverOpen.value = false;
  currentHighlightId.value = null;
}

function handleExplainSelection() {
  currentTerm.value = floatingToolbar.value.selectedText;
  const surrounding =
    extractSurroundingContext(window.getSelection()) ||
    floatingToolbar.value.surroundingContext ||
    "";
  currentContext.value = surrounding || currentChunk.value?.chapterTitle || "";
  floatingToolbar.value.visible = false;
  isNotePopoverOpen.value = false;
  currentHighlightId.value = null;
  isExplainerOpen.value = true;
}

async function handleHighlightAndNote() {
  if (!floatingToolbar.value.selectedText || !currentChunk.value?.id) return;
  if (isCreatingHighlight.value) return;

  if (isNotePopoverOpen.value) return;

  isCreatingHighlight.value = true;
  try {
    const highlight = await notesStore.createHighlight({
      documentChunkId: currentChunk.value.id,
      selectedText: floatingToolbar.value.selectedText.trim(),
    });
    currentHighlightId.value = highlight.id;
    isNotePopoverOpen.value = true;
    toast.success(t("reader.toast_highlight_success"));
  } catch (err: unknown) {
    toast.error(err instanceof Error ? err.message : t("reader.toast_highlight_error"));
    floatingToolbar.value.visible = false;
    isNotePopoverOpen.value = false;
    currentHighlightId.value = null;
  } finally {
    isCreatingHighlight.value = false;
  }
}
</script>

<template>
  <div
    class="h-dvh flex flex-col overflow-hidden bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-100 transition-colors duration-200"
  >
    <!-- Top Sticky Reader Navigation Bar -->
    <ReaderHeaderBar
      :book="book"
      :current-chunk="currentChunk"
      :active-chunk-index="activeChunkIndex"
      :total-chunks="totalChunks"
      :is-toc-open="isTocOpen"
      :progress-percentage="progressPercentage"
      @toggle-toc="isTocOpen = !isTocOpen"
      @open-mobile-toc="isMobileTocOpen = true"
      @prev-slice="goToPrevSlice"
      @next-slice="goToNextSlice"
    />

    <!-- Main Body: Responsive TOC Sidebar + Reading Article Pane -->
    <div class="flex-1 flex overflow-hidden relative">
      <!-- Responsive TOC Sidebar (Desktop Collapsible & Mobile Slide-over Drawer) -->
      <ReaderTocSidebar
        :book="book"
        :active-chunk-index="activeChunkIndex"
        :completed-slices="completedSlices"
        :total-chunks="totalChunks"
        :is-desktop-open="isTocOpen"
        :is-mobile-open="isMobileTocOpen"
        :is-exporting-markdown="isExportingMarkdown"
        @select-chunk="selectChunk"
        @close-mobile-toc="isMobileTocOpen = false"
        @export-markdown="handleExportMarkdown"
      />

      <!-- Main Reading Article Pane -->
      <main
        id="main"
        ref="articleScrollContainer"
        class="flex-1 overflow-y-auto p-4 sm:p-8 md:p-12 lg:p-16 flex justify-center selection:bg-brand-500/30"
        @mouseup="handleTextSelection"
      >
        <!-- Loading State -->
        <div
          v-if="libraryStore.isLoading || (isLoadingSlice && !currentChunk?.originalTextMarkdown)"
          class="flex flex-col items-center justify-center gap-3 py-20 text-slate-400"
        >
          <div
            class="w-8 h-8 rounded-full border-2 border-brand-500 border-t-transparent animate-spin"
          ></div>
          <span class="text-sm">{{ $t("reader.loading_chapter") }}</span>
        </div>

        <!-- JIT Curating State (Current Slice is uncurated & actively being formatted by AI) -->
        <div
          v-else-if="
            currentChunk &&
            !currentChunk.isAiFormatted &&
            !isViewingRawTemporarily &&
            isCuratingCurrentSlice
          "
          class="py-24 flex flex-col items-center justify-center text-center space-y-4 max-w-md mx-auto my-auto"
        >
          <div
            class="w-14 h-14 rounded-2xl bg-brand-50 dark:bg-brand-500/10 border border-brand-200/80 dark:border-brand-500/20 flex items-center justify-center shadow-sm"
          >
            <Loader2
              class="w-7 h-7 text-brand-600 dark:text-brand-400 animate-spin"
              :stroke-width="1.5"
            />
          </div>
          <div class="space-y-2">
            <h3
              class="text-base sm:text-lg font-bold text-slate-900 dark:text-white"
            >
              {{ $t("reader.curating_title") }}
            </h3>
            <p
              class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 leading-relaxed"
            >
              {{ $t("reader.curating_desc") }}
            </p>
          </div>
        </div>

        <!-- AI Curation Error State (Retry or View Raw Temporarily) -->
        <div
          v-else-if="
            currentChunk &&
            !currentChunk.isAiFormatted &&
            !isViewingRawTemporarily &&
            curationError
          "
          class="py-20 flex flex-col items-center justify-center text-center space-y-5 max-w-md mx-auto my-auto"
        >
          <div
            class="w-14 h-14 rounded-2xl bg-amber-50/60 dark:bg-amber-950/20 border border-amber-200/80 dark:border-amber-500/20 flex items-center justify-center shadow-sm"
          >
            <AlertCircle class="w-7 h-7 text-amber-600 dark:text-amber-400" />
          </div>
          <div class="space-y-2">
            <h3
              class="text-base sm:text-lg font-bold text-slate-900 dark:text-white"
            >
              {{ $t("reader.curate_error_title") }}
            </h3>
            <p
              class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 leading-relaxed"
            >
              {{ $t("reader.curate_error_desc") }}
            </p>
          </div>
          <div class="flex flex-wrap items-center justify-center gap-3 pt-2">
            <button
              @click="retryCurateCurrentSlice"
              class="px-4 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white text-xs sm:text-sm font-semibold transition-all shadow-sm active:scale-95 flex items-center gap-1.5 whitespace-nowrap shrink-0"
            >
              <RefreshCw class="w-4 h-4" />
              <span>{{ $t("reader.retry_ai") }}</span>
            </button>
            <button
              @click="handleViewRawTemporarily"
              class="px-4 py-2.5 rounded-xl border border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-canvas-elevated text-slate-700 dark:text-slate-300 text-xs sm:text-sm font-semibold transition-all active:scale-95 whitespace-nowrap shrink-0"
            >
              <span>{{ $t("reader.view_raw_temporary") }}</span>
            </button>
          </div>
        </div>
        <!-- Article Content Card -->
        <div
          v-else-if="currentChunk"
          class="w-full space-y-8 sm:space-y-10 transition-all duration-200"
          :class="[readingWidthClass]"
        >
          <!-- Ephemeral Raw Text Fallback Amber Banner -->
          <div
            v-if="isViewingRawTemporarily"
            class="p-4 rounded-2xl bg-amber-50/70 dark:bg-amber-950/20 border border-amber-200/80 dark:border-amber-500/20 flex items-center justify-between gap-3 text-xs sm:text-sm text-amber-800 dark:text-amber-300 shadow-sm"
          >
            <div class="flex items-center gap-2.5 min-w-0">
              <AlertTriangle
                class="w-4 h-4 shrink-0 text-amber-600 dark:text-amber-400"
              />
              <span class="leading-snug">{{
                $t("reader.viewing_raw_notice")
              }}</span>
            </div>
            <button
              @click="retryCurateCurrentSlice"
              class="px-3 py-1.5 rounded-xl bg-amber-600 hover:bg-amber-700 text-white font-semibold text-xs transition-colors shrink-0 whitespace-nowrap shadow-sm"
            >
              {{ $t("reader.retry_ai") }}
            </button>
          </div>
          <!-- Chapter Meta Header -->
          <div
            class="space-y-3 sm:space-y-4 pb-5 sm:pb-6 border-b border-slate-200/80 dark:border-white/[0.08]"
          >
            <div
              class="flex items-center gap-2 sm:gap-3 text-xs font-bold text-brand-700 dark:text-brand-400 uppercase tracking-wider"
            >
              <span
                class="px-2.5 py-1 rounded-lg bg-brand-50 dark:bg-brand-500/10 border border-brand-200/80 dark:border-brand-500/20"
              >
                {{
                  $t("reader.slice_badge", {
                    current: currentChunk.chunkOrder,
                    total: totalChunks,
                  })
                }}
              </span>
              <span
                class="flex items-center gap-1 text-slate-500 dark:text-slate-400 font-normal"
              >
                <Clock class="w-3.5 h-3.5" />
                {{
                  $t("reader.reading_time", {
                    minutes: currentChunk.estimatedReadMinutes || 3,
                  })
                }}
              </span>
            </div>

            <h1
              class="text-xl sm:text-3xl lg:text-4xl font-extrabold text-slate-900 dark:text-white tracking-tight leading-tight"
            >
              {{ currentChunk.chapterTitle }}
            </h1>

            <ReaderAudioPlayer
              :chunk="currentChunk"
              :book-title="book?.title"
              :book-language="book?.language"
              @auto-advance="handleAutoAdvance"
              @seek-slice="handleSeekSlice"
            />
          </div>

          <!-- Markdown Body -->
          <!-- eslint-disable-next-line vue/no-v-html -- Shared renderer disables raw HTML, validates URLs, and uses escaped Shiki/code fences. -->
          <article v-html="renderedMarkdown"
            class="markdown-body prose prose-slate dark:prose-invert max-w-full min-w-0 break-words prose-headings:font-bold prose-headings:tracking-tight prose-headings:text-slate-900 dark:prose-headings:text-white prose-a:text-brand-600 dark:prose-a:text-brand-400 hover:prose-a:underline prose-code:font-mono prose-code:px-2 prose-code:py-0.5 prose-code:rounded-lg prose-code:text-xs prose-code:sm:text-sm prose-code:bg-slate-100 prose-code:text-slate-800 prose-code:border prose-code:border-slate-200/90 dark:prose-code:bg-canvas-elevated dark:prose-code:text-brand-300 dark:prose-code:border-white/[0.08] prose-code:font-medium prose-code:before:content-none prose-code:after:content-none prose-blockquote:not-italic prose-blockquote:before:content-none prose-blockquote:after:content-none prose-p:my-4 transition-all duration-150"
            :class="[fontFamilyClass]"
            :style="{
              fontSize: fontSizePx,
              lineHeight: lineHeightValue
            }"
          ></article>

          <!-- Key Takeaways Callout -->
          <div
            v-if="hasValidTakeaways"
            class="p-4 sm:p-6 rounded-3xl bg-brand-50/50 dark:bg-brand-500/10 border border-brand-200/80 dark:border-brand-500/20 space-y-3"
          >
            <div
              class="flex items-center gap-2 text-xs sm:text-sm font-bold text-brand-900 dark:text-brand-300 uppercase tracking-wider"
            >
              <CheckCircle2 class="w-4 h-4 text-brand-600 dark:text-brand-400" :stroke-width="1.5" />
              <span>{{ $t("reader.key_takeaways") }}</span>
            </div>
            <ul class="space-y-2">
              <li
                v-for="(takeaway, idx) in currentChunk.keyTakeaways"
                :key="idx"
                class="text-sm md:text-lg text-slate-700 dark:text-slate-300 flex items-start gap-2.5 leading-relaxed"
              >
                <span
                  class="w-1.5 h-1.5 rounded-full bg-brand-500 mt-2 shrink-0"
                ></span>
                <span>{{ takeaway }}</span>
              </li>
            </ul>
          </div>

          <!-- Bottom Symmetrical Navigation Cards & Progress Footer -->
          <div
            class="pt-6 mt-8 sm:mt-12 border-t border-slate-200/80 dark:border-white/[0.08] space-y-3"
          >
            <!-- Progress Meta Bar -->
            <div
              class="flex items-center justify-between text-xs font-semibold text-slate-500 dark:text-slate-400 px-1"
            >
              <div class="flex items-center gap-1.5">
                <BookOpen class="w-3.5 h-3.5 text-brand-500/80" />
                <span>{{ $t("reader.progress_label") }}</span>
              </div>
              <div class="flex items-center gap-2">
                <span>{{
                  $t("reader.done", {
                    count: activeChunkIndex + 1,
                    total: totalChunks,
                  })
                }}</span>
                <span class="text-slate-300 dark:text-slate-700">•</span>
                <span class="font-bold text-slate-700 dark:text-slate-300"
                  >{{ progressPercentage }}%</span
                >
              </div>
            </div>

            <!-- Symmetrical 2-Column Card Grid -->
            <ReaderNavigationCards
              :prev-chunk="prevChunk"
              :next-chunk="nextChunk"
              :active-chunk-index="activeChunkIndex"
              :total-chunks="totalChunks"
              @prev-slice="goToPrevSlice"
              @next-slice="goToNextSlice"
            />
          </div>
        </div>
      </main>
    </div>

    <!-- Scoped Floating Selection Action Toolbar (Teleported to Body) -->
    <Teleport to="body">
      <div
        v-if="floatingToolbar.visible"
        @mousedown.stop
        class="fixed z-50 -translate-x-1/2 flex flex-col items-center gap-1.5 p-1 rounded-2xl bg-slate-900/95 dark:bg-canvas-elevated/95 backdrop-blur-xl text-white shadow-2xl border border-slate-700/60 dark:border-white/[0.12] animate-in fade-in zoom-in-95 duration-150"
        :style="{
          left: `${floatingToolbar.x}px`,
          top: `${floatingToolbar.y}px`,
        }"
      >
        <!-- Horizontal Action Buttons -->
        <div class="flex items-center gap-1">
          <!-- 1. Explain with Gemini -->
          <button
            @click="handleExplainSelection"
            class="flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white font-semibold text-xs shadow-sm transition-all duration-150 whitespace-nowrap shrink-0"
          >
            <MessageSquare class="w-3.5 h-3.5" />
            <span>{{ $t("reader.explain_with_gemini") }}</span>
          </button>

          <!-- 2. Highlight/Note -->
          <button
            @click="handleHighlightAndNote"
            :disabled="isCreatingHighlight"
            :class="[
              'flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-xs font-semibold transition-all duration-150 whitespace-nowrap shrink-0 disabled:opacity-50',
              isNotePopoverOpen
                ? 'bg-brand-600 text-white shadow-sm'
                : 'bg-brand-500/10 text-brand-300 border border-brand-500/20 hover:bg-brand-500/20 hover:text-white'
            ]"
            :title="$t('reader.highlight_note')"
          >
            <Loader2 v-if="isCreatingHighlight" class="w-3.5 h-3.5 animate-spin" />
            <Highlighter v-else class="w-3.5 h-3.5" />
            <span>{{ $t("reader.highlight_note") }}</span>
          </button>

          <!-- 3. Copy -->
          <button
            @click="handleCopySelection"
            class="flex items-center gap-1.5 px-2.5 py-1.5 rounded-xl text-xs font-semibold text-slate-300 hover:text-white hover:bg-white/[0.08] transition-all duration-150 whitespace-nowrap shrink-0"
          >
            <Copy class="w-3.5 h-3.5" />
            <span>{{ $t("reader.copy") }}</span>
          </button>
        </div>

        <!-- Expandable Note Popover -->
        <div
          v-if="isNotePopoverOpen"
          class="w-72 sm:w-80 max-w-[calc(100vw-2rem)] p-3 bg-slate-950/95 dark:bg-canvas-elevated/95 backdrop-blur-xl rounded-2xl border border-slate-700/60 dark:border-white/[0.12] text-left flex flex-col gap-2.5 shadow-2xl animate-in fade-in slide-in-from-top-2 duration-150"
        >
          <!-- Quote preview -->
          <div class="text-xs text-slate-300 dark:text-slate-300 italic line-clamp-2 border-l-2 border-brand-500/60 pl-2.5 py-0.5">
            "{{ floatingToolbar.selectedText }}"
          </div>

          <!-- Note reflection textarea -->
          <textarea
            v-model="noteText"
            rows="3"
            :placeholder="$t('reader.note_placeholder')"
            class="w-full text-xs bg-slate-900 dark:bg-canvas-subtle border border-slate-700/80 dark:border-white/[0.10] rounded-lg p-2 text-slate-100 placeholder:text-slate-500 focus:outline-none focus:border-brand-500 transition-colors resize-none"
            autofocus
          ></textarea>

          <!-- Optional tags input -->
          <div class="relative flex items-center">
            <input
              v-model="tagInput"
              type="text"
              :placeholder="$t('reader.tags_placeholder')"
              class="w-full text-xs bg-slate-900 dark:bg-canvas-subtle border border-slate-700/80 dark:border-white/[0.10] rounded-lg px-2.5 py-1.5 text-slate-100 placeholder:text-slate-500 focus:outline-none focus:border-brand-500 transition-colors"
              @keydown.enter.prevent="handleSaveNote"
            />
          </div>

          <!-- Action buttons -->
          <div class="flex items-center justify-end gap-2 pt-1 border-t border-slate-800 dark:border-white/[0.08]">
            <button
              @click="cancelNotePopover"
              class="px-2.5 py-1 text-xs text-slate-400 hover:text-white rounded-lg hover:bg-slate-800 dark:hover:bg-canvas-subtle transition-colors"
            >
              {{ $t("reader.cancel") }}
            </button>
            <button
              @click="handleSaveNote"
              :disabled="isSavingNote"
              class="flex items-center gap-1.5 px-3 py-1 bg-brand-600 hover:bg-brand-500 text-white text-xs font-semibold rounded-lg shadow-sm disabled:opacity-50 transition-colors"
            >
              <Loader2 v-if="isSavingNote" class="w-3 h-3 animate-spin" />
              <span>{{ $t("reader.save_note") }}</span>
            </button>
          </div>
        </div>
      </div>
    </Teleport>

    <!-- Term Explainer Tooltip Modal -->
    <TermExplainerModal
      v-if="isExplainerOpen"
      :term="currentTerm"
      :context-label="book?.title || ''"
      :context="currentContext"
      @close="isExplainerOpen = false"
    />

  </div>
</template>

<style scoped>
:deep(.markdown-body p),
:deep(.markdown-body li),
:deep(.markdown-body blockquote),
:deep(.prose p),
:deep(.prose li) {
  font-size: inherit !important;
  line-height: inherit !important;
}
</style>
