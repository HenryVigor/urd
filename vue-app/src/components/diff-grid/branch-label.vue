<template>
    <sticky-rail
        :slide-limit="value.slideLimit"
        class="font-bold italic text-xs"
        :style="value.style"
    >
        <button class="w-full h-6 flex items-start" @click="$emit('click')">
            <marquee
                :expand="value.extendsToEnd"
                :right-padding="value.rightPadding"
            >
                {{ value.name }}
            </marquee>
        </button>
    </sticky-rail>
</template>

<script setup>
import Marquee from '@/components/marquee.vue'
import StickyRail from '@/components/sticky-rail.vue'

defineProps({
    value: {
        type: Object,
        required: true,
    },
})

defineEmits(['click'])
</script>
