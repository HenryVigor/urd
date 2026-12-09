<!-- TODO: Fix marquee not taking effect when elements on page change (when new branch in created on diff grid) -->
<template>
    <div
        ref="containerEl"
        class="flex whitespace-nowrap"
        :class="props.expand ? 'w-max overflow-visible' : 'overflow-hidden'"
    >
        <span
            ref="contentEl"
            class="inline-block pr-[0.2em]"
            :class="[
                { marquee: overflow > 0 && !props.expand },
                props.center ? 'mx-auto' : '',
            ]"
            :style="{
                '--marquee-distance': `-${overflow}px`,
                '--marquee-duration': `${duration}s`,
            }"
        >
            <slot />
        </span>

        <span
            v-if="props.expand && props.rightPadding"
            aria-hidden="true"
            class="inline-block"
            :style="{ width: `${props.rightPadding}px` }"
        />
    </div>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'

const props = defineProps({
    expand: Boolean,
    center: Boolean,
    rightPadding: {
        type: Number,
        default: 0,
    },
})

const containerEl = ref(null)
const contentEl = ref(null)
const overflow = ref(0)

const duration = computed(() => overflow.value / 21)

let observer

onMounted(() => {
    observer = new ResizeObserver(measure)
    observer.observe(containerEl.value)
    observer.observe(contentEl.value)
})

onBeforeUnmount(() => observer?.disconnect())

function measure() {
    if (!containerEl.value || !contentEl.value) return

    overflow.value = Math.max(
        0,
        Math.ceil(contentEl.value.scrollWidth - containerEl.value.clientWidth),
    )
}
</script>

<style scoped>
.marquee {
    animation: marquee var(--marquee-duration) ease-in-out infinite alternate;
}

@media (prefers-reduced-motion: reduce) {
    .marquee {
        animation: none;
    }
}

@keyframes marquee {
    0%,
    15% {
        transform: translateX(0);
    }
    85%,
    100% {
        transform: translateX(var(--marquee-distance));
    }
}
</style>
