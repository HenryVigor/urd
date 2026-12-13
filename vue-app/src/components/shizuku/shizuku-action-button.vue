<template>
    <get-shizuku-button
        v-if="status.status == 'unavailable' && !status.installed"
        @error="$emit('error', $event)"
    />

    <request-shizuku-permission-button
        v-else-if="status.status == 'permission_required'"
        @error="$emit('error', $event)"
    />

    <open-shizuku-button v-else @error="$emit('error', $event)" />
</template>

<script setup>
import GetShizukuButton from './get-shizuku-button.vue'
import OpenShizukuButton from './open-shizuku-button.vue'
import RequestShizukuPermissionButton from './request-shizuku-permission-button.vue'

defineProps({
    status: {
        type: Object,
        required: true,
    },
})

defineEmits(['error'])
</script>
