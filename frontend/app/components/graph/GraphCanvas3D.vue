<script setup lang="ts">
import { ref, shallowRef, watch, onMounted, onBeforeUnmount, computed } from 'vue'
import { useEventListener, useDebounceFn } from '@vueuse/core'
import {
  Compass,
  ZoomIn,
  ZoomOut,
  Maximize2,
  Type
} from 'lucide-vue-next'
import { useKnowledgeGraphStore, type GraphNode, type GraphEdge } from '~/stores/useKnowledgeGraphStore'
import type { ForceGraph3DInstance, NodeObject, LinkObject } from '3d-force-graph'
import type { Camera, Scene, WebGLRenderer, Object3D } from 'three'
import type { TrackballControls } from 'three/examples/jsm/controls/TrackballControls.js'

type Graph3DNode = GraphNode & NodeObject
type Graph3DLink = Omit<GraphEdge, 'source' | 'target'> & LinkObject<Graph3DNode>
type Graph3DInstance = ForceGraph3DInstance<Graph3DNode, Graph3DLink>
// Runtime supports null to keep the default mesh without an extended label.
// three-forcegraph's declaration omits that supported accessor result.
type Graph3DWithNullableLabel = Omit<Graph3DInstance, 'nodeThreeObject'> & {
  nodeThreeObject(accessor: (node: Graph3DNode) => Object3D | null): Graph3DInstance
}
import {
  getCategoryPalette,
  EDGE_FAMILY_LINK_WIDTH_3D,
  EDGE_PARTICLE_SPEED,
  NODE_TYPE_COLOR,
  SM2_STATUS_COLOR,
  normalizeSm2Status,
  resolveEdgeFamily
} from '~/utils/graphVisualTokens'
import { useCategoryStore } from '~/stores/useCategoryStore'
const { t, locale } = useI18n()
const emit = defineEmits<{
  (e: 'ready', graph: Graph3DInstance): void
}>()

const store = useKnowledgeGraphStore()
const categoryStore = useCategoryStore()
const colorMode = useColorMode()
const isDark = computed(() => colorMode.value === 'dark')

const containerRef = ref<HTMLDivElement | null>(null)
const graphInstance = shallowRef<Graph3DInstance | null>(null)
const scene = shallowRef<Scene | null>(null)
const camera = shallowRef<Camera | null>(null)
const renderer = shallowRef<WebGLRenderer | null>(null)
const controls = shallowRef<TrackballControls | null>(null)
const isAutoRotate = ref(false)
const hoveredNode = ref<GraphNode | null>(null)
const showAllLabels = ref(false)

function toggleAllLabels() {
  showAllLabels.value = !showAllLabels.value
  if (graphInstance.value) {
    graphInstance.value.refresh()
  }
}

// Node sizing by entity hierarchy
function getNodeVal(node: GraphNode): number {
  const type = (node.type || '').toLowerCase()
  if (type === 'pillar') return 24
  if (type === 'chunk') return 10
  if (type === 'book') return 8
  if (type === 'card') return 5
  return 4 // highlight
}

function matchesLegendType(node: GraphNode, legendType: string): boolean {
  const nodeType = (node.type || '').toLowerCase()
  const status = (node.status || 'learning').toLowerCase()

  if (legendType === 'pillar') return nodeType === 'pillar'
  if (legendType === 'chunk') return nodeType === 'chunk'
  if (legendType === 'book') return nodeType === 'book'
  if (legendType === 'highlight') return nodeType === 'highlight'
  if (legendType === 'card') return nodeType === 'card'
  if (legendType === 'learning') return nodeType === 'card' && status === 'learning'
  if (legendType === 'reviewing') return nodeType === 'card' && status === 'reviewing'
  if (legendType === 'mastered') return nodeType === 'card' && status === 'mastered'
  return true
}

function hexToRgba(hex: string, alpha: number): string {
  if (hex.startsWith('rgba')) {
    return hex.replace(/[\d.]+\)$/, `${alpha})`)
  }
  if (!hex.startsWith('#') || hex.length < 7) {
    return hex
  }
  const r = parseInt(hex.slice(1, 3), 16)
  const g = parseInt(hex.slice(3, 5), 16)
  const b = parseInt(hex.slice(5, 7), 16)
  return `rgba(${r}, ${g}, ${b}, ${alpha})`
}

function getBaseNodeColor(node: GraphNode): string {
  const type = (node.type || '').toLowerCase()
  if (type === 'card') return SM2_STATUS_COLOR[normalizeSm2Status(node.status)]
  if (type === 'book') return NODE_TYPE_COLOR.book
  if (type === 'highlight') return NODE_TYPE_COLOR.highlight
  const palette = getCategoryPalette(node.categoryId)
  return type === 'chunk' ? palette.border : palette.fill
}

// Node color resolver with interactive legend hover dimming
function getNodeColor(node: GraphNode): string {
  const baseColor = getBaseNodeColor(node)
  const hoveredLegend = store.hoveredLegendType
  if (hoveredLegend) {
    const matches = matchesLegendType(node, hoveredLegend)
    if (!matches) {
      return hexToRgba(baseColor, 0.15)
    }
  }
  return baseColor
}

function isEdgeConnectedToNode(edge: Graph3DLink, targetNodeId: string | null): boolean {
  if (!targetNodeId) return false
  const sourceId = typeof edge.source === 'object' ? edge.source?.id : edge.source
  const targetId = typeof edge.target === 'object' ? edge.target?.id : edge.target
  return sourceId === targetNodeId || targetId === targetNodeId
}

const HTML_ENTITIES: Record<string, string> = {
  '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
}

function escapeHtml(value: string): string {
  return value.replace(/[&<>"']/g, character => HTML_ENTITIES[character]!)
}

// This callback returns HTML to the graph library, so every user-controlled field is escaped.
function getTooltipHtml(node: GraphNode): string {
  const dark = isDark.value
  const type = escapeHtml((node.type || 'Node').toUpperCase())
  const catDesc = (node.categoryId ? categoryStore.getCategoryById(node.categoryId) : undefined) ?? node.category
  const category = escapeHtml(catDesc ? categoryStore.getCategoryName(catDesc, locale.value) : '')
  const inactiveBadge = catDesc && !catDesc.isActive ? ` <span style="font-size: 12px; color: #f59e0b; font-weight: 700;">(${escapeHtml(t('categories.inactive'))})</span>` : ''
  const bg = dark ? 'rgba(15, 23, 42, 0.92)' : 'rgba(255, 255, 255, 0.95)'
  const clr = dark ? '#f8fafc' : '#0f172a'
  const subClr = dark ? '#94a3b8' : '#64748b'
  const border = dark ? 'rgba(51, 65, 85, 0.8)' : 'rgba(203, 213, 225, 0.8)'

  let extra = ''
  if (node.type === 'card') {
    extra = `<div style="font-size: 12px; margin-top: 4px; color: #a78bfa;">Interval: ${node.intervalDays ?? 1}d • EF: ${(node.easeFactor ?? 2.5).toFixed(2)}</div>`
  } else if (node.type === 'chunk' && node.subtitle) {
    extra = `<div style="font-size: 12px; margin-top: 4px; color: #38bdf8;">${escapeHtml(node.subtitle)}</div>`
  } else if (node.type === 'highlight' && node.tags?.length) {
    extra = `<div style="font-size: 12px; margin-top: 4px; color: #38bdf8;">Tags: ${escapeHtml(node.tags.slice(0, 3).join(', '))}</div>`
  }

  return `
    <div style="background: ${bg}; color: ${clr}; border: 1px solid ${border}; border-radius: 12px; padding: 10px 14px; font-family: ui-sans-serif, system-ui, sans-serif; box-shadow: 0 10px 25px -5px rgba(0,0,0,0.3); max-width: 260px; pointer-events: none;">
      <div style="display: flex; align-items: center; gap: 6px; margin-bottom: 4px;">
        <span style="font-size: 12px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.5px; background: rgba(56, 189, 248, 0.2); color: #38bdf8; padding: 2px 6px; border-radius: 6px;">${type}</span>
        <span style="font-size: 12px; color: ${subClr};">${category}${inactiveBadge}</span>
      </div>
      <div style="font-size: 13px; font-weight: 700; line-height: 1.3;">${escapeHtml(store.getNodeLabel(node, locale.value))}</div>
      ${extra}
    </div>
  `
}

function updateGraphData() {
  if (!graphInstance.value) return

  const nodes = store.filteredNodes.map((n) => ({
    ...n,
    x: undefined,
    y: undefined,
    z: undefined
  }))

  const nodeIds = new Set(nodes.map((n) => n.id))
  const edges = store.filteredEdges
    .filter((e) => nodeIds.has(e.source) && nodeIds.has(e.target))
    .map((e) => ({
      ...e,
      source: e.source,
      target: e.target
    }))

  graphInstance.value.graphData({ nodes, links: edges })
}
function fitScreen() {
  if (!graphInstance.value) return
  if (isAutoRotate.value) {
    isAutoRotate.value = false
    stopAutoRotate()
  }
  graphInstance.value.zoomToFit(1200, 60)
}

let autoRotateRafId: number | null = null
let currentOrbitAngle = 0

function startAutoRotate() {
  if (autoRotateRafId !== null || !graphInstance.value) return

  const cam = camera.value || graphInstance.value.camera?.()
  if (cam) {
    const pos = cam.position
    currentOrbitAngle = Math.atan2(pos.x, pos.z)
  }

  // Smooth orbital rotation: ~60s for full 360 revolution (~0.0017 rad per frame at 60fps)
  const angleDelta = (2 * Math.PI) / 3600

  function rotateStep() {
    if (!graphInstance.value) {
      stopAutoRotate()
      return
    }

    const cam = camera.value || graphInstance.value.camera?.()
    if (!cam) return

    const pos = cam.position
    const radius = Math.hypot(pos.x, pos.z) || 450
    currentOrbitAngle += angleDelta

    graphInstance.value.cameraPosition({
      x: radius * Math.sin(currentOrbitAngle),
      y: pos.y,
      z: radius * Math.cos(currentOrbitAngle)
    })

    autoRotateRafId = requestAnimationFrame(rotateStep)
  }

  autoRotateRafId = requestAnimationFrame(rotateStep)
}

function stopAutoRotate() {
  if (autoRotateRafId !== null) {
    cancelAnimationFrame(autoRotateRafId)
    autoRotateRafId = null
  }
}

function onControlStart() {
  stopAutoRotate()
}

function onControlEnd() {
  if (isAutoRotate.value) {
    startAutoRotate()
  }
}

function toggleAutoRotate() {
  isAutoRotate.value = !isAutoRotate.value
  if (isAutoRotate.value) {
    startAutoRotate()
  } else {
    stopAutoRotate()
  }
}

function zoomIn() {
  if (!graphInstance.value) return
  const cam = camera.value || graphInstance.value.camera?.()
  if (cam) {
    const pos = cam.position
    graphInstance.value.cameraPosition(
      { x: pos.x * 0.75, y: pos.y * 0.75, z: pos.z * 0.75 },
      undefined,
      400
    )
  }
}

function zoomOut() {
  if (!graphInstance.value) return
  const cam = camera.value || graphInstance.value.camera?.()
  if (cam) {
    const pos = cam.position
    graphInstance.value.cameraPosition(
      { x: pos.x * 1.3, y: pos.y * 1.3, z: pos.z * 1.3 },
      undefined,
      400
    )
  }
}

onMounted(async () => {
  if (typeof window === 'undefined' || !containerRef.value) return

  try {
    // Dynamic import to eliminate SSR ReferenceError: window is not defined
    const ForceGraph3DModule = await import('3d-force-graph')
    // Add the store-owned node/link overload omitted by the packaged constructor declaration.
    const ForceGraph3D = ForceGraph3DModule.default as (new (
      element: HTMLElement,
      config?: import('3d-force-graph').ConfigOptions
    ) => Graph3DWithNullableLabel) & typeof ForceGraph3DModule.default
    const SpriteTextModule = await import('three-spritetext')
    const SpriteText = SpriteTextModule.default

    const bgClr = isDark.value ? '#09090b' : '#f8fafc'

    const fg = new ForceGraph3D(containerRef.value)
      .nodeThreeObject((node) => {
        const isPillar = node.type === 'pillar'
        const isBook = node.type === 'book'
        const isSelected = store.selectedNodeId === node.id
        const isHovered = hoveredNode.value?.id === node.id

        // Level of Detail (LOD) Decluttering:
        // Restrict billboard text labels strictly to Pillar Hubs at overview distance.
        // Reveal non-pillar labels only when showAllLabels is toggled on, or upon hover/selection.
        if (!isPillar && !showAllLabels.value && !isSelected && !isHovered) {
          return null
        }

        const sprite = new SpriteText(store.getNodeLabel(node, locale.value) || node.id)
        sprite.color = isDark.value ? '#ffffff' : '#0f172a'
        sprite.textHeight = isPillar ? 7 : (isBook ? 5.5 : 4)
        sprite.backgroundColor = isDark.value ? 'rgba(18, 18, 21, 0.85)' : 'rgba(255, 255, 255, 0.85)'
        sprite.padding = [1.5, 3]
        sprite.borderRadius = 4
        sprite.position.y = isPillar ? 22 : (isBook ? 15 : 11)
        return sprite
      })
      .backgroundColor(bgClr)
      .showNavInfo(false)
      .nodeId('id')
      .nodeVal(getNodeVal)
      .nodeColor(getNodeColor)
      .nodeLabel(getTooltipHtml)
      .nodeResolution(24)
      .nodeRelSize(3)
      .nodeThreeObjectExtend(true)
      .linkSource('source')
      .linkTarget('target')
      .linkColor((edge) => {
        const activeNodeId = hoveredNode.value?.id || store.selectedNodeId
        if (activeNodeId && isEdgeConnectedToNode(edge, activeNodeId)) {
          return '#38bdf8'
        }
        return isDark.value ? 'rgba(148, 163, 184, 0.22)' : 'rgba(100, 116, 139, 0.28)'
      })
      .linkWidth((edge) => {
        const activeNodeId = hoveredNode.value?.id || store.selectedNodeId
        return activeNodeId && isEdgeConnectedToNode(edge, activeNodeId)
          ? 2.5
          : EDGE_FAMILY_LINK_WIDTH_3D[resolveEdgeFamily(edge.relationType)]
      })
      .linkOpacity(0.35)
      .linkDirectionalParticles((edge) => {
        const activeNodeId = hoveredNode.value?.id || store.selectedNodeId
        return activeNodeId && isEdgeConnectedToNode(edge, activeNodeId) ? 4 : 0
      })
      .linkDirectionalParticleWidth(1.8)
      .linkDirectionalParticleSpeed(EDGE_PARTICLE_SPEED)
      // Bounded physics warmup to avoid UI freeze and save mobile battery
      .warmupTicks(70)
      .cooldownTicks(120)
      .cooldownTime(2500)
      .onNodeClick((node) => {
        if (!node) return
        store.selectNode(node.id)

        // Disarm auto-rotation on node selection to focus camera on selected entity
        if (isAutoRotate.value) {
          isAutoRotate.value = false
          stopAutoRotate()
        }
        // Smooth camera fly-to on selection
        if (graphInstance.value && node.x !== undefined) {
          const distance = 90
          const distRatio = 1 + distance / Math.hypot(node.x || 1, node.y || 1, node.z || 1)
          graphInstance.value.cameraPosition(
            { x: (node.x || 0) * distRatio, y: (node.y || 0) * distRatio, z: (node.z || 0) * distRatio },
            { x: node.x ?? 0, y: node.y ?? 0, z: node.z ?? 0 },
            1200
          )
        }
      })
      .onNodeHover((node) => {
        hoveredNode.value = node || null
        if (containerRef.value) {
          containerRef.value.style.cursor = node ? 'pointer' : 'default'
        }
      })
      .onBackgroundClick(() => {
        store.selectNode(null)
      })

    graphInstance.value = fg
    scene.value = fg.scene?.() || null
    camera.value = fg.camera?.() || null
    renderer.value = fg.renderer?.() || null
    // The library defaults to TrackballControls but exposes only object in its declaration.
    controls.value = fg.controls() as TrackballControls

    // Configure the existing trackball navigation limits.
    if (controls.value) {
      controls.value.maxDistance = 1400
      controls.value.minDistance = 30
    }

    // Pause auto-rotation during manual drag interaction and resume if enabled
    if (controls.value && typeof controls.value.addEventListener === 'function') {
      controls.value.addEventListener('start', onControlStart)
      controls.value.addEventListener('end', onControlEnd)
    }

    updateGraphData()
    emit('ready', fg)

    // Initial camera position overview
    setTimeout(() => {
      if (graphInstance.value) {
        graphInstance.value.cameraPosition({ x: 0, y: 100, z: 420 }, { x: 0, y: 0, z: 0 }, 1500)
      }
    }, 400)
  } catch (err) {
    console.error('Failed to initialize 3D Knowledge Graph WebGL canvas:', err)
  }
})

// Watch for data changes
watch(
  () => [store.filteredNodes, store.filteredEdges, store.activePillars, locale.value],
  () => {
    updateGraphData()
  },
  { deep: true }
)

// Watch for dark mode changes
watch(
  isDark,
  (dark) => {
    if (!graphInstance.value) return
    graphInstance.value.backgroundColor(dark ? '#09090b' : '#f8fafc')
  }
)

// Watch for view mode changes (e.g. switching back to 2D view)
watch(
  () => store.viewMode,
  (mode) => {
    if (mode !== '3d') {
      isAutoRotate.value = false
      stopAutoRotate()
    }
  }
)

// Watch for interactive visual legend hover dimming
watch(
  () => store.hoveredLegendType,
  () => {
    if (graphInstance.value) {
      graphInstance.value.refresh()
    }
  }
)

const handleResize3D = useDebounceFn(() => {
  if (graphInstance.value && containerRef.value) {
    const width = containerRef.value.clientWidth
    const height = containerRef.value.clientHeight
    if (width > 0 && height > 0) {
      graphInstance.value.width(width)
      graphInstance.value.height(height)
    }
  }
}, 150)

useEventListener(typeof window !== 'undefined' ? window : null, 'resize', handleResize3D)

onBeforeUnmount(() => {
  stopAutoRotate()
  if (controls.value && typeof controls.value.removeEventListener === 'function') {
    controls.value.removeEventListener('start', onControlStart)
    controls.value.removeEventListener('end', onControlEnd)
  }
  if (graphInstance.value) {
    try {
      graphInstance.value._destructor?.()
    } catch {
      // ignore destructor error on unmount
    }
    graphInstance.value = null
  }
  scene.value = null
  camera.value = null
  renderer.value = null
  controls.value = null
})

defineExpose({
  fitScreen,
  toggleAutoRotate,
  toggleAllLabels,
  showAllLabels
})
</script>

<template>
  <div class="w-full h-full relative overflow-hidden">
    <!-- WebGL Canvas Container -->
    <div ref="containerRef" class="w-full h-full" />

    <!-- 3D Navigation & Orbit HUD Floating Toolbar (Bottom Right) -->
    <div class="absolute bottom-5 right-5 z-20 flex flex-col gap-2 pointer-events-auto">
      <!-- Auto Rotate Toggle -->
      <button
        type="button"
        :class="[
          'p-2.5 rounded-xl shadow-lg border backdrop-blur-md transition-all active:scale-95 flex items-center justify-center',
          isAutoRotate
            ? 'bg-brand-500 text-white border-brand-400 shadow-brand-500/20'
            : 'bg-white/80 dark:bg-canvas-elevated/80 text-slate-700 dark:text-slate-200 border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.1]'
        ]"
        :title="$t('graph.autoRotate')"
        :aria-label="$t('graph.autoRotate')"
        @click="toggleAutoRotate"
      >
        <Compass class="w-4 h-4" :class="{ 'animate-spin': isAutoRotate }" />
      </button>

      <!-- Show All Labels / LOD Toggle (Clean Cosmos vs Full Inspection) -->
      <button
        type="button"
        :class="[
          'p-2.5 rounded-xl shadow-lg border backdrop-blur-md transition-all active:scale-95 flex items-center justify-center',
          showAllLabels
            ? 'bg-brand-500 text-white border-brand-400 shadow-brand-500/20'
            : 'bg-white/80 dark:bg-canvas-elevated/80 text-slate-700 dark:text-slate-200 border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.1]'
        ]"
        :title="showAllLabels ? $t('graph.hud.hideLabels') : $t('graph.hud.showLabels')"
        :aria-label="showAllLabels ? $t('graph.hud.hideLabels') : $t('graph.hud.showLabels')"
        @click="toggleAllLabels"
      >
        <Type class="w-4 h-4" />
      </button>

      <!-- Fit Screen / Reset Camera -->
      <button
        type="button"
        class="p-2.5 rounded-xl bg-white/80 dark:bg-canvas-elevated/80 text-slate-700 dark:text-slate-200 border border-slate-200/80 dark:border-white/[0.08] shadow-lg backdrop-blur-md hover:bg-slate-100 dark:hover:bg-white/[0.1] transition-all active:scale-95 flex items-center justify-center"
        :title="$t('graph.resetCamera')"
        :aria-label="$t('graph.resetCamera')"
        @click="fitScreen"
      >
        <Maximize2 class="w-4 h-4" />
      </button>

      <!-- Zoom In -->
      <button
        type="button"
        class="p-2.5 rounded-xl bg-white/80 dark:bg-canvas-elevated/80 text-slate-700 dark:text-slate-200 border border-slate-200/80 dark:border-white/[0.08] shadow-lg backdrop-blur-md hover:bg-slate-100 dark:hover:bg-white/[0.1] transition-all active:scale-95 flex items-center justify-center"
        title="Zoom in"
        aria-label="Zoom in"
        @click="zoomIn"
      >
        <ZoomIn class="w-4 h-4" />
      </button>

      <!-- Zoom Out -->
      <button
        type="button"
        class="p-2.5 rounded-xl bg-white/80 dark:bg-canvas-elevated/80 text-slate-700 dark:text-slate-200 border border-slate-200/80 dark:border-white/[0.08] shadow-lg backdrop-blur-md hover:bg-slate-100 dark:hover:bg-white/[0.1] transition-all active:scale-95 flex items-center justify-center"
        title="Zoom out"
        aria-label="Zoom out"
        @click="zoomOut"
      >
        <ZoomOut class="w-4 h-4" />
      </button>
    </div>
  </div>
</template>
