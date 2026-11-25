<template>
    <button
        class="border-3 rounded-full bg-blue-300"
        :class="[head ? 'border-4' : '', diff.IsSnapshot ? 'bg-green-600' : '']"
        :style="{ width: `${size}px`, height: `${size}px` }"
        @click="$emit('click')"
    >
        <template v-if="head">
            <font-awesome-icon
                v-if="diff.IsSnapshot"
                :icon="faCamera"
                class="text-lg pt-1"
            />

            <font-awesome-icon
                v-else
                :icon="faCircle"
                class="text-lg pt-1.25"
            />
        </template>

        <template v-else>
            <font-awesome-icon
                v-if="diff.IsSnapshot"
                :icon="faCameraRegular"
                class="text-lg pt-1"
            />

            <font-awesome-icon
                v-else
                :icon="faCircleRegular"
                class="text-lg pt-1.25"
            />
        </template>
    </button>
</template>

<script setup>
import {
    faCamera as faCameraRegular,
    faCircle as faCircleRegular,
} from '@fortawesome/free-regular-svg-icons'
import { faCamera, faCircle } from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'

defineProps({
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
</script>
