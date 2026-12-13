<template>
    <modal v-model="open" title="Shizuku access">
        <template #header-left>
            <icon-button
                :icon="faCircleLeft"
                icon-class="text-xl text-blue-800"
                class="!size-8"
                @click="close"
            />
            <div class="text-lg font-semibold">Add Protected Folder</div>
        </template>

        <div
            class="text-sm"
            :class="{ 'text-red-500': shizukuStatus?.status == 'error' }"
        >
            {{ shizukuStatus?.message }}
        </div>

        <template v-if="shizukuStatus?.status != 'connecting'">
            <template v-if="shizukuStatus?.status == 'ready'">
                <div class="text-sm font-semibold">Folder path</div>

                <input
                    id="shizuku-path"
                    v-model="form.path"
                    class="w-full rounded border px-2 py-1
                        placeholder:text-gray-600"
                    :placeholder="`${defaultPath}...`"
                    spellcheck="false"
                    autofocus
                    @keyup.enter="trackShizukuFolder"
                />
            </template>

            <div class="flex items-center justify-end gap-4">
                <div class="text-xs text-red-500">{{ shizukuError }}</div>

                <icon-button
                    v-if="shizukuStatus.status == 'ready'"
                    :icon="faFolderPlus"
                    icon-class="text-xl text-blue-800"
                    :disabled="shizukuActionBusy"
                    class="!h-8 w-fit text-sm"
                    @click="trackShizukuFolder"
                >
                    Track this folder
                </icon-button>

                <shizuku-action-button
                    v-else
                    :status="shizukuStatus"
                    @error="shizukuError = $event"
                />
            </div>
        </template>

        <load-indicator
            v-else
            :icon="faShizuku"
            message="Connecting to Shizuku..."
            flip
        />
    </modal>
</template>

<script setup>
import { faCircleLeft, faFolderPlus } from '@fortawesome/free-solid-svg-icons'
import { ref } from 'vue'
import IconButton from '@/components/icon-button.vue'
import Modal from '@/components/modal.vue'
import { faShizuku } from '@/icons/shizuku'
import { post } from '@/util/helpers'
import LoadIndicator from '../load-indicator.vue'
import ShizukuActionButton from './shizuku-action-button.vue'

defineProps({
    shizukuStatus: {
        type: Object,
        required: true,
    },
})

const open = defineModel()

const shizukuActionBusy = ref(false)
const shizukuError = ref('')
const defaultPath = '/storage/emulated/0/Android/data/'

const form = ref({
    path: defaultPath,
})

async function trackShizukuFolder() {
    if (shizukuActionBusy.value) return

    shizukuActionBusy.value = true
    shizukuError.value = ''

    try {
        const pathParts = form.value.path.split('/').filter(Boolean)
        const name = pathParts[pathParts.length - 1]

        if (!name) throw new Error('Enter a folder path first.')

        await post('shizuku/probe', { path: form.value.path })

        await post('folders', { name, path: form.value.path })

        close()

        await refresh()
    } catch (e) {
        shizukuError.value = e.message
    } finally {
        shizukuActionBusy.value = false
    }
}

function close() {
    open.value = false
    form.value.path = defaultPath
}
</script>
