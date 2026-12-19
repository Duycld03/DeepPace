<script setup lang="ts">
import { ref, watch, onMounted, onBeforeUnmount, type PropType } from 'vue'
import type { Core } from 'cytoscape'
import { Compass } from 'lucide-vue-next'
import { getCategoryPalette, NODE_TYPE_COLOR, SM2_STATUS_COLOR, normalizeSm2Status } from '~/utils/graphVisualTokens'

const props = defineProps({
  cy: {
    type: Object as PropType<Core | null>,
    default: null
  }
})

const canvasRef = ref<HTMLCanvasElement | null>(null)

function getNodeColor(categoryId?: string | null, type?: string, status?: string): string {
  const t = type?.toLowerCase()
  if (t === 'book') return NODE_TYPE_COLOR.book
  if (t === 'card') return SM2_STATUS_COLOR[normalizeSm2Status(status)]
  if (t === 'highlight') return NODE_TYPE_COLOR.highlight
  const palette = getCategoryPalette(categoryId)
  return t === 'chunk' ? palette.border : palette.fill
}

function drawMinimap() {
  const canvas = canvasRef.value
  if (!canvas) return
  const ctx = canvas.getContext('2d')
  if (!ctx) return

  ctx.clearRect(0, 0, canvas.width, canvas.height)

  const cyInstance = props.cy
  if (!cyInstance || cyInstance.nodes().length === 0) {
    // Render placeholder subtle mesh
    ctx.fillStyle = 'rgba(148, 163, 184, 0.2)'
    ctx.font = '10px ui-sans-serif, system-ui, sans-serif'
    ctx.textAlign = 'center'
    ctx.textBaseline = 'middle'
    ctx.fillText('No nodes visible', canvas.width / 2, canvas.height / 2)
    return
  }

  const nodes = cyInstance.nodes()
  const bb = nodes.boundingBox()

  if (bb.w <= 0 || bb.h <= 0) return

  const padding = 12
  const scaleX = (canvas.width - padding * 2) / bb.w
  const scaleY = (canvas.height - padding * 2) / bb.h
  const scale = Math.min(scaleX, scaleY)

  const cx = (bb.x1 + bb.x2) / 2
  const cy = (bb.y1 + bb.y2) / 2

  function toX(modelX: number): number {
    return canvas!.width / 2 + (modelX - cx) * scale
  }
  function toY(modelY: number): number {
    return canvas!.height / 2 + (modelY - cy) * scale
  }

  // 1. Draw nodes as colored dots
  nodes.forEach((node) => {
    const pos = node.position()
    const x = toX(pos.x)
    const y = toY(pos.y)
    const data = node.data()
    const color = getNodeColor(data.categoryId, data.type, data.status)

    ctx.beginPath()
    ctx.arc(x, y, 2.5, 0, Math.PI * 2)
    ctx.fillStyle = color
    ctx.fill()
  })

  // 2. Draw current viewport boundary
  const extent = cyInstance.extent()
  const vx1 = toX(extent.x1)
  const vy1 = toY(extent.y1)
  const vx2 = toX(extent.x2)
  const vy2 = toY(extent.y2)

  const rectX = Math.min(vx1, vx2)
  const rectY = Math.min(vy1, vy2)
  const rectW = Math.abs(vx2 - vx1)
  const rectH = Math.abs(vy2 - vy1)

  // Viewport highlight
  ctx.fillStyle = 'rgba(56, 189, 248, 0.15)'
  ctx.fillRect(rectX, rectY, rectW, rectH)

  ctx.strokeStyle = 'rgba(56, 189, 248, 0.85)'
  ctx.lineWidth = 1.5
  ctx.strokeRect(rectX, rectY, rectW, rectH)
}

function onCanvasClick(evt: MouseEvent) {
  const canvas = canvasRef.value
  const cyInstance = props.cy
  if (!canvas || !cyInstance || cyInstance.nodes().length === 0) return

  const rect = canvas.getBoundingClientRect()
  const clickX = evt.clientX - rect.left
  const clickY = evt.clientY - rect.top

  const bb = cyInstance.nodes().boundingBox()
  if (bb.w <= 0 || bb.h <= 0) return

  const padding = 12
  const scale = Math.min((canvas.width - padding * 2) / bb.w, (canvas.height - padding * 2) / bb.h)
  const cx = (bb.x1 + bb.x2) / 2
  const cy = (bb.y1 + bb.y2) / 2

  const modelX = cx + (clickX - canvas.width / 2) / scale
  const modelY = cy + (clickY - canvas.height / 2) / scale

  if (Number.isFinite(modelX) && Number.isFinite(modelY)) {
    const zoom = cyInstance.zoom()
    cyInstance.animate({
      pan: {
        x: cyInstance.width() / 2 - modelX * zoom,
        y: cyInstance.height() / 2 - modelY * zoom
      },
      duration: 300
    })
  }
}

function attachListeners(cyInstance: Core | null) {
  if (!cyInstance) return
  cyInstance.on('render pan zoom position add remove', drawMinimap)
}

function detachListeners(cyInstance: Core | null) {
  if (!cyInstance) return
  cyInstance.off('render pan zoom position add remove', drawMinimap)
}

watch(
  () => props.cy,
  (newCy, oldCy) => {
    if (oldCy) detachListeners(oldCy)
    if (newCy) {
      attachListeners(newCy)
      drawMinimap()
    }
  }
)

onMounted(() => {
  if (props.cy) {
    attachListeners(props.cy)
  }
  drawMinimap()
})

onBeforeUnmount(() => {
  if (props.cy) {
    detachListeners(props.cy)
  }
})
</script>

<template>
  <div
    class="glass-panel p-2.5 space-y-1.5 select-none rounded-2xl border border-slate-200/90 dark:border-white/[0.08] dark:bg-canvas-subtle"
  >
    <div class="flex items-center justify-between px-1">
      <span class="flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
        <Compass class="w-3.5 h-3.5 text-brand-500" />
        Minimap
      </span>
    </div>
    <canvas
      ref="canvasRef"
      width="160"
      height="100"
      class="rounded-xl bg-slate-100/90 dark:bg-canvas cursor-pointer block border border-slate-200/50 dark:border-white/[0.08]"
      title="Click to pan viewport"
      @click="onCanvasClick"
    />
  </div>
</template>
