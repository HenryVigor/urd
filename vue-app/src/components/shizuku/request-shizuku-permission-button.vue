<template>
    <icon-button
        :icon="faUpRightFromSquare"
        icon-class="text-xl text-blue-800"
        class="!h-8 w-fit text-sm"
        :disabled="busy"
        @click="requestShizukuPermission"
    >
        Request permission
    </icon-button>
</template>

<script setup>
import { faUpRightFromSquare } from '@fortawesome/free-solid-svg-icons'
import { ref } from 'vue'
import IconButton from '@/components/icon-button.vue'
import { post } from '@/util/helpers'

const emit = defineEmits(['error'])

const busy = ref(false)

async function requestShizukuPermission() {
    if (busy.value) return

    busy.value = true

    try {
        await post('shizuku/permission', {})
    } catch (e) {
        emit('error', e)
    } finally {
        busy.value = false
    }
}
</script>
