<template>
    <modal v-model="open" title="Rename Branch">
        <template #header-left>
            <icon-button
                :icon="faCircleLeft"
                icon-class="text-xl text-blue-800"
                class="!size-8"
                @click="close"
            />

            <div class="font-semibold text-lg">Rename Branch</div>
        </template>

        <template #header-right>
            <icon-button
                :icon="renaming ? faSpinner : faCheck"
                :disabled="renaming || !form.name"
                :spin="renaming"
                :icon-class="[
                    'text-lg',
                    renaming ? 'text-gray-600' : 'text-green-700',
                ]"
                class="!size-8"
                @click="rename"
            />
        </template>

        <input
            ref="nameInput"
            v-model="form.name"
            :placeholder="branch?.name"
            autofocus
            class="w-full px-2 py-1 border rounded placeholder:text-gray-600"
            @keyup.enter="rename"
        />
    </modal>
</template>

<script setup>
import {
    faCheck,
    faCircleLeft,
    faSpinner,
} from '@fortawesome/free-solid-svg-icons'
import { computed, ref } from 'vue'
import IconButton from '@/components/icon-button.vue'
import Modal from '@/components/modal.vue'
import { patch } from '@/util/helpers.ts'

const emit = defineEmits(['rename'])
const branch = defineModel({ default: null })

const open = computed({
    get: () => !!branch.value,
    set: (value) => {
        if (!value) close()
    },
})
const renaming = ref(false)

const form = ref({
    name: '',
})

function close() {
    form.value.name = ''
    branch.value = null
}

async function rename() {
    if (renaming.value) return

    renaming.value = true

    try {
        const data = { name: form.value.name }
        await patch(`branches/${branch.value.id}/rename`, data)

        emit('rename', branch.value.id, form.value.name)
    } catch (e) {
        console.error(`An error occurred while renaming a branch: ${e}`)
    } finally {
        renaming.value = false
        close()
    }
}
</script>
