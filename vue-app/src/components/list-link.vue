<!-- TODO: Ensure updating indicators show up on correct list links when list changes -->
<!-- TODO: Investigate both folders disappearing for a moment when one was archived -->
<template>
    <div class="h-10">
        <!-- Delete mode -->
        <list-link-mode
            v-if="mode == 'delete'"
            @cancel="mode = ''"
            @confirm="destroy"
        >
            <marquee
                center
                class="flex h-full w-full items-center rounded border text-lg"
            >
                <div class="px-2 font-bold">Permanently delete {{ name }}?</div>
            </marquee>
        </list-link-mode>

        <!-- Archive Mode -->
        <list-link-mode
            v-else-if="mode == 'archive'"
            @cancel="mode = ''"
            @confirm="archive"
        >
            <marquee
                center
                class="flex h-full w-full items-center rounded border text-lg"
            >
                <div class="px-2">Archive {{ name }}?</div>
            </marquee>
        </list-link-mode>

        <!-- Restore mode -->
        <list-link-mode
            v-else-if="mode == 'restore'"
            @cancel="mode = ''"
            @confirm="restore"
        >
            <marquee
                center
                class="flex h-full w-full items-center rounded border text-lg"
            >
                <div class="px-2">Restore {{ name }}?</div>
            </marquee>
        </list-link-mode>

        <!-- Edit mode -->
        <list-link-mode
            v-else-if="mode == 'edit'"
            @cancel="mode = ''"
            @confirm="rename"
        >
            <input
                ref="nameInput"
                v-model="form.name"
                placeholder="New name"
                class="w-full rounded border px-4"
                @keyup.enter="rename"
            />
        </list-link-mode>

        <!-- Default mode -->
        <div v-else class="flex h-full gap-1">
            <icon-button
                v-if="archived"
                :icon="destroying ? faSpinner : faTrashCan"
                :disabled="updating"
                :spin="destroying"
                :icon-class="[
                    'text-xl',
                    destroying ? 'text-gray-500' : 'text-red-600',
                ]"
                @click="mode = 'delete'"
            />

            <icon-button
                v-if="!archived && !hideArchiveButton"
                :icon="archiving ? faSpinner : faBoxOpen"
                :disabled="updating"
                :spin="archiving"
                :icon-class="[
                    'text-xl',
                    restoring ? 'text-gray-500' : 'text-gray-600',
                ]"
                @click="mode = 'archive'"
            />

            <icon-button
                v-if="archived && !hideRestoreButton"
                :icon="restoring ? faSpinner : faRotateLeft"
                :disabled="!restorable || updating"
                :spin="restoring"
                :icon-class="[
                    'text-xl',
                    restoring ? 'text-gray-500' : 'text-green-700',
                ]"
                @click="mode = 'restore'"
            />

            <icon-button
                :icon="renaming ? faSpinner : faPencilAlt"
                :disabled="updating"
                :spin="renaming"
                :icon-class="[
                    'text-xl',
                    renaming ? 'text-gray-500' : 'text-yellow-500',
                ]"
                @click="mode = 'edit'"
            />

            <router-link
                :to="{ path: `/${routePrefix}/${id}`, state: state }"
                class="flex w-full min-w-0 items-center justify-between gap-4
                    rounded border px-1"
            >
                <font-awesome-icon
                    :icon="archived ? archivedIcon : currentIcon"
                    class="shrink-0 text-2xl"
                    :class="archived ? 'text-gray-600' : 'text-blue-800'"
                />

                <marquee class="min-w-0 flex-1 text-lg font-semibold">
                    {{ name }}
                </marquee>

                <font-awesome-icon
                    :icon="faCircleRight"
                    class="shrink-0 text-2xl text-blue-800"
                />
            </router-link>
        </div>
    </div>
</template>

<script setup>
import {
    faBoxOpen,
    faCircleRight,
    faPencilAlt,
    faRotateLeft,
    faSpinner,
    faTrashCan,
} from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import { computed, ref, watch } from 'vue'
import IconButton from '@/components/icon-button.vue'
import listLinkMode from '@/components/list-link-mode.vue'
import { del, patch, post } from '@/util/helpers'
import Marquee from './marquee.vue'

const props = defineProps({
    id: {
        type: Number,
        required: true,
    },
    name: {
        type: String,
        required: true,
    },
    path: {
        type: String,
        required: true,
    },
    currentIcon: {
        type: Object,
        required: true,
    },
    archivedIcon: {
        type: Object,
        required: true,
    },
    routePrefix: {
        type: String,
        required: true,
    },
    state: {
        type: Object,
        default: () => {},
    },
    archived: Boolean,
    restorable: Boolean,
    hideArchiveButton: Boolean,
    hideRestoreButton: Boolean,
})

const emit = defineEmits([
    'destroy',
    'archive',
    'restore',
    'restore-start',
    'restore-end',
    'rename',
])

const mode = ref('')

const nameInput = ref(null)

const destroying = ref(false)
const archiving = ref(false)
const restoring = ref(false)
const renaming = ref(false)

watch(
    () => props.id,
    () => {
        mode.value = ''
        form.value.name = props.name
    },
)

watch(
    mode,
    () => {
        if (mode.value == 'edit') {
            form.value.name = props.name
            nameInput.value?.focus()
        }
    },
    { flush: 'post' },
)

const form = ref({
    name: props.name,
})

const updating = computed(() => {
    return (
        destroying.value || archiving.value || restoring.value || renaming.value
    )
})

async function destroy() {
    if (updating.value) return

    mode.value = ''
    destroying.value = true

    try {
        await del(`${props.routePrefix}/${props.id}`)

        emit('destroy')
    } catch (e) {
        console.error(`An error occurred while deleting: ${e}`)
    } finally {
        destroying.value = false
    }
}

async function archive() {
    if (updating.value) return

    mode.value = ''
    archiving.value = true

    try {
        await post(`${props.routePrefix}/${props.id}/archive`)

        emit('archive')
    } catch (e) {
        console.error(`An error occurred while restoring: ${e}`)
    } finally {
        archiving.value = false
    }
}

async function restore() {
    if (updating.value) return

    mode.value = ''
    restoring.value = true
    emit('restore-start')

    try {
        await post(`${props.routePrefix}/${props.id}/restore`)

        emit('restore')
    } catch (e) {
        console.error(`An error occurred while restoring: ${e}`)
    } finally {
        restoring.value = false
        emit('restore-end')
    }
}

async function rename() {
    if (updating.value) return

    mode.value = ''
    renaming.value = true

    try {
        const data = { name: form.value.name }
        await patch(`${props.routePrefix}/${props.id}/rename`, data)

        emit('rename', form.value.name)
    } catch (e) {
        console.error(`An error occurred while renaming: ${e}`)
    } finally {
        renaming.value = false
    }
}
</script>
