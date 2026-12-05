<template>
    <div ref="containerEl" class="absolute top-0 left-0">
        <div ref="boundaryEl" class="w-full">
            <div ref="contentEl" class="sticky inline-block max-w-full left-0">
                <slot />
            </div>
        </div>
    </div>
</template>

<script setup>
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'

const props = defineProps({
    slideLimit: {
        type: Number,
        default: -1,
    },
})

const containerEl = ref(null)
const boundaryEl = ref(null)
const contentEl = ref(null)

let resizeObserver

watch(() => props.slideLimit, updateBoundary)

onMounted(() => {
    resizeObserver = new ResizeObserver(updateBoundary)
    resizeObserver.observe(containerEl.value)
    resizeObserver.observe(contentEl.value)
    updateBoundary()
})

onBeforeUnmount(() => {
    resizeObserver?.disconnect()
})

function updateBoundary() {
    if (!containerEl.value || !boundaryEl.value || !contentEl.value) return

    const containerWidth = containerEl.value.getBoundingClientRect().width
    const contentWidth = contentEl.value.getBoundingClientRect().width
    const availableSlide = Math.max(0, containerWidth - contentWidth)
    const slideDistance = Math.min(
        availableSlide,
        Math.max(0, props.slideLimit),
    )

    boundaryEl.value.style.width = `${contentWidth + slideDistance}px`
}
</script>
