<template>
    <button
        :class="buttonClass"
        :style="{ width: `${size}px`, height: `${size}px` }"
        @click="$emit('click')"
    >
        <font-awesome-icon :icon="icon" :class="iconClass" />
    </button>
</template>

<script setup>
import {
    faCamera as faCameraRegular,
    faCircle as faCircleRegular,
} from '@fortawesome/free-regular-svg-icons'
import { faCamera, faCircle } from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import { clsx as cn } from 'clsx'
import { computed } from 'vue'

const props = defineProps({
    diff: {
        type: Object,
        required: true,
    },
    size: {
        type: Number,
        required: true,
    },
    head: Boolean,
})

defineEmits(['click'])

const buttonClass = computed(() => {
    let bg

    if (props.diff.IsSnapshot) {
        bg = props.diff.Message ? 'bg-green-600' : 'bg-green-500'
    } else {
        bg = props.diff.Message ? 'bg-blue-400' : 'bg-blue-300'
    }

    return cn(
        'flex items-center justify-center rounded-full',
        bg,
        props.head ? 'border-4' : 'border-3',
    )
})

const icon = computed(() => {
    if (props.diff.IsSnapshot) return props.head ? faCamera : faCameraRegular

    return props.head ? faCircle : faCircleRegular
})

const iconClass = computed(() => {
    return cn('!size-1/2', {
        'rounded-full border-2 border-[rgba(0,0,0,0.7)] p-[10%]':
            props.diff.Message,
    })
})
</script>
