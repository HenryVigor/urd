<template>
    <sticky-rail
        :slide-limit="value.slideLimit"
        class="text-xs font-bold italic"
        :style="value.style"
    >
        <button
            class="flex h-6 w-full items-start"
            :style="
                value.extendsToEnd ? undefined : { maxWidth: value.style.width }
            "
            @click="$emit('click')"
        >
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
