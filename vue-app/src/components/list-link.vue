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
                class="w-full rounded border px-4 placeholder:text-gray-600"
                @keyup.enter="rename"
            />
        </list-link-mode>

        <!-- Default mode -->
        <div v-else class="flex h-full gap-1">
            <icon-button
                v-if="archived"
                :icon="isDestroying ? faSpinner : faTrashCan"
                :disabled="updating"
                :spin="isDestroying"
                :icon-class="[
                    'text-xl',
                    isDestroying ? 'text-gray-500' : 'text-red-600',
                ]"
                @click="mode = 'delete'"
            />

            <icon-button
                v-if="!archived && !hideArchiveButton"
                :icon="isArchiving ? faSpinner : faBoxOpen"
                :disabled="updating"
                :spin="isArchiving"
                :icon-class="[
                    'text-xl',
                    isArchiving ? 'text-gray-500' : 'text-gray-600',
                ]"
                @click="mode = 'archive'"
            />

            <icon-button
                v-if="archived && !hideRestoreButton"
                :icon="isRestoring ? faSpinner : faRotateLeft"
                :disabled="!restorable || updating"
                :spin="isRestoring"
                :icon-class="[
                    'text-xl',
                    isRestoring ? 'text-gray-500' : 'text-green-700',
                ]"
                @click="mode = 'restore'"
            />

            <icon-button
                :icon="isRenaming ? faSpinner : faPencilAlt"
                :disabled="updating"
                :spin="isRenaming"
                :icon-class="[
                    'text-xl',
                    isRenaming ? 'text-gray-500' : 'text-yellow-500',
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
                    :class="linkIconClass"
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
import clsx from 'clsx'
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
    pendingAction: {
        type: String,
        default: '',
    },
    completeUpdate: {
        type: Function,
        required: true,
    },
    hideArchiveButton: Boolean,
    hideRestoreButton: Boolean,
    needsShizuku: Boolean,
    shizukuStatus: {
        type: Object,
        default: null,
    },
})

const emit = defineEmits([
    'destroy',
    'archive',
    'restore',
    'rename',
    'update-start',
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

const activeAction = computed(() => {
    return (
        props.pendingAction ||
        (destroying.value && 'destroy') ||
        (archiving.value && 'archive') ||
        (restoring.value && 'restore') ||
        (renaming.value && 'rename') ||
        ''
    )
})

const isDestroying = computed(() => activeAction.value == 'destroy')
const isArchiving = computed(() => activeAction.value == 'archive')
const isRestoring = computed(() => activeAction.value == 'restore')
const isRenaming = computed(() => activeAction.value == 'rename')
const updating = computed(() => activeAction.value != '')

const shizukuAlert = computed(() => {
    return (
        !props.archived &&
        props.needsShizuku &&
        props.shizukuStatus &&
        props.shizukuStatus.status != 'ready'
    )
})

const linkIconClass = computed(() => {
    let color

    if (props.archived) color = 'text-gray-600'
    else color = shizukuAlert.value ? 'text-red-600' : 'text-blue-800'

    return clsx('shrink-0 text-2xl', color, { 'fa-fade': shizukuAlert.value })
})

async function destroy() {
    if (updating.value) return

    const id = props.id
    const routePrefix = props.routePrefix
    const completeUpdate = props.completeUpdate

    mode.value = ''
    destroying.value = true
    emit('update-start', 'destroy')

    try {
        await del(`${routePrefix}/${id}`)

        emit('destroy')
    } catch (e) {
        console.error(`An error occurred while deleting: ${e}`)
    } finally {
        destroying.value = false
        completeUpdate('destroy')
    }
}

async function archive() {
    if (updating.value) return

    const id = props.id
    const routePrefix = props.routePrefix
    const completeUpdate = props.completeUpdate

    mode.value = ''
    archiving.value = true
    emit('update-start', 'archive')

    try {
        await post(`${routePrefix}/${id}/archive`)

        emit('archive')
    } catch (e) {
        console.error(`An error occurred while archiving: ${e}`)
    } finally {
        archiving.value = false
        completeUpdate('archive')
    }
}

async function restore() {
    if (updating.value) return

    const id = props.id
    const routePrefix = props.routePrefix
    const completeUpdate = props.completeUpdate

    mode.value = ''
    restoring.value = true
    emit('update-start', 'restore')

    try {
        await post(`${routePrefix}/${id}/restore`)

        emit('restore')
    } catch (e) {
        console.error(`An error occurred while restoring: ${e}`)
    } finally {
        restoring.value = false
        completeUpdate('restore')
    }
}

async function rename() {
    if (updating.value) return

    const id = props.id
    const routePrefix = props.routePrefix
    const completeUpdate = props.completeUpdate

    mode.value = ''
    renaming.value = true
    emit('update-start', 'rename')

    try {
        const data = { name: form.value.name }
        await patch(`${routePrefix}/${id}/rename`, data)

        emit('rename', form.value.name)
    } catch (e) {
        console.error(`An error occurred while renaming: ${e}`)
    } finally {
        renaming.value = false
        completeUpdate('rename')
    }
}
</script>
