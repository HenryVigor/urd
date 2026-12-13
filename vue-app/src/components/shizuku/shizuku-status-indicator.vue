<template>
    <template v-if="showIndicator">
        <font-awesome-icon
            :icon="faShizuku"
            class="text-lg"
            :class="indicatorClass"
            @click="showShizukuStatusModal = true"
        />

        <modal v-model="showShizukuStatusModal">
            <template #header-left>
                <icon-button
                    :icon="faCircleLeft"
                    icon-class="text-xl text-blue-800"
                    class="!size-8"
                    @click="showShizukuStatusModal = false"
                />

                <div class="text-lg font-semibold">Shizuku Status</div>
            </template>

            <template #header-right>
                <div class="flex size-8 items-center justify-center">
                    <font-awesome-icon
                        :icon="faCircle"
                        :class="indicatorClass"
                    />
                </div>
            </template>

            <div><span class="font-bold">Status:</span> {{ statusLabel }}</div>

            <div v-if="status.message" class="text-sm">
                {{ status.message }}
            </div>

            <div
                v-if="status.supported"
                class="flex items-center justify-end gap-4"
            >
                <div v-if="actionError" class="text-sm text-red-500">
                    {{ actionError }}
                </div>

                <open-shizuku-button
                    v-if="status.status == 'ready'"
                    @error="actionError = $event"
                />

                <shizuku-action-button
                    v-else
                    :status="status"
                    @error="actionError = $event"
                />
            </div>
        </modal>
    </template>
</template>

<script setup>
import { faCircle, faCircleLeft } from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import clsx from 'clsx'
import { computed, ref } from 'vue'
import { faShizuku } from '@/icons/shizuku'
import IconButton from '../icon-button.vue'
import Modal from '../modal.vue'
import OpenShizukuButton from './open-shizuku-button.vue'
import ShizukuActionButton from './shizuku-action-button.vue'

const props = defineProps({
    status: {
        type: Object,
        required: true,
    },
    trackedNeedsShizuku: Boolean,
    alwaysShow: Boolean,
})

const showShizukuStatusModal = ref(false)
const actionError = ref('')

const alertMode = computed(() => {
    return props.trackedNeedsShizuku && props.status.status != 'ready'
})

const showIndicator = computed(() => {
    return props.alwaysShow || alertMode.value
})

const indicatorClass = computed(() => {
    let color

    switch (props.status.status) {
        case 'ready':
            color = 'text-green-700'
            break
        case 'connecting':
            color = 'text-gray-400'
            break
        default:
            color = 'text-red-600'
            break
    }

    const fade = props.status.status == 'connecting' || alertMode.value

    return clsx(color, { 'fa-fade': fade })
})

const statusLabel = computed(() => {
    switch (props.status.status) {
        case 'unsupported':
            return 'Unsupported'
        case 'unavailable':
            return 'Unavailable'
        case 'permission_required':
            return 'Permission Required'
        case 'connecting':
            return 'Connecting...'
        case 'ready':
            return 'Ready'
        case 'error':
            return 'Error'
        default:
            return '???'
    }
})
</script>
