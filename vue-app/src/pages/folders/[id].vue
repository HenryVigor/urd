<template>
    <layout>
        <template #header-left>
            <icon-button
                v-if="mode == 'tracked' || folder?.Archived"
                :to="{
                    path: '/folders',
                    query: {
                        mode: folder?.Archived ? 'archived' : 'tracked',
                    },
                }"
                :icon="faCircleLeft"
                icon-class="text-2xl text-blue-800 shrink-0"
            />

            <icon-button
                v-else
                :icon="faCircleLeft"
                icon-class="text-2xl text-blue-800 shrink-0"
                @click="mode = 'tracked'"
            />

            <div class="min-w-0 px-1">
                <marquee class="w-full text-xl">{{ folder?.Name }}</marquee>

                <marquee class="w-full text-xs text-gray-600">
                    {{ folder?.Path }}
                </marquee>
            </div>

            <shizuku-status-indicator
                v-if="shizukuStatus"
                :status="shizukuStatus"
                :tracked-needs-shizuku="trackedNeedsShizuku"
                :always-show="alwaysShowShizukuIndicator"
            />
        </template>

        <template #header-right>
            <font-awesome-icon
                v-if="mode == 'archived'"
                :icon="faBoxOpen"
                class="shrink-0 text-3xl text-gray-600"
            />

            <icon-button
                v-else-if="archivedFiles.length"
                :icon="faBoxOpen"
                icon-class="text-xl text-gray-600"
                class="shrink-0"
                @click="mode = 'archived'"
            >
                Show Archived Files
            </icon-button>
        </template>

        <template v-if="folder?.Files == null">
            <load-indicator
                v-if="longLoad"
                :icon="faFile"
                message="Loading files..."
                flip
                class="m-auto"
            />
        </template>

        <template v-else-if="mode == 'archived'">
            <file-link-scroller
                v-if="archivedFiles.length"
                :files="archivedFiles"
                :folder="folder"
                :pending-actions="pendingFileActions"
                :complete-update="_updateEnd"
                :shizuku-status="shizukuStatus"
                @destroy="_destroy"
                @restore="_restore"
                @rename="_rename"
                @update-start="_updateStart"
            />

            <load-indicator
                v-else
                :icon="faFileCircleXmark"
                message="This folder has no archived files"
                class="m-auto"
            />
        </template>

        <template v-else>
            <file-link-scroller
                v-if="trackedFiles.length"
                :files="trackedFiles"
                :folder="folder"
                :pending-actions="pendingFileActions"
                :complete-update="_updateEnd"
                :shizuku-status="shizukuStatus"
                @rename="_rename"
                @update-start="_updateStart"
            />

            <load-indicator
                v-else
                :icon="faFileCircleXmark"
                message="This folder has no tracked files"
                class="m-auto"
            />
        </template>
    </layout>
</template>

<script setup>
import { faFile } from '@fortawesome/free-regular-svg-icons'
import {
    faBoxOpen,
    faCircleLeft,
    faFileCircleXmark,
} from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import _ from 'lodash'
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import FileLinkScroller from '@/components/file-link-scroller.vue'
import IconButton from '@/components/icon-button.vue'
import LoadIndicator from '@/components/load-indicator.vue'
import Marquee from '@/components/marquee.vue'
import ShizukuStatusIndicator from '@/components/shizuku/shizuku-status-indicator.vue'
import Layout from '@/layouts/layout.vue'
import { get, waitForDataChanges } from '@/util/helpers'
import { useShizukuOverview } from '@/util/use-shizuku-overview'
import 'vue-virtual-scroller/dist/vue-virtual-scroller.css'

const route = useRoute()
const router = useRouter()
const folderId = computed(() => route.params.id)

const cachedFolder = window.history.state?.folder
const folder = ref(
    cachedFolder?.Id === Number(folderId.value) ? cachedFolder : null,
)
const refreshing = ref(false)
const longLoad = ref(false)
const pendingFileActions = ref(new Map())
const {
    status: shizukuStatus,
    trackedNeedsShizuku,
    refresh: refreshShizukuOverview,
} = useShizukuOverview()

let refreshPending = false
const changeController = new AbortController()

const trackedFiles = computed(() => {
    return _.filter(folder.value?.Files, { Archived: false })
})

const archivedFiles = computed(() => {
    return _.filter(folder.value?.Files, { Archived: true })
})

const initialMode = computed(() => {
    if (route.query.mode) return route.query.mode

    return folder.value?.Archived ? 'archived' : 'tracked'
})

const alwaysShowShizukuIndicator = computed(() => {
    return (
        mode.value == 'archived' &&
        !folder.value.Archived &&
        folder.value.NeedsShizuku
    )
})

const mode = ref(initialMode.value)

watch(
    () => folderId.value,
    (id) => {
        const cachedFolder = window.history.state?.folder
        folder.value = cachedFolder?.Id === Number(id) ? cachedFolder : null
        pendingFileActions.value.clear()

        mode.value =
            route.query.mode ??
            (folder.value?.Archived ? 'archived' : 'tracked')

        void Promise.all([refresh(), refreshShizukuOverview()])
    },
)

onMounted(async () => {
    let loadIndicatorTimer

    try {
        loadIndicatorTimer = setTimeout(() => (longLoad.value = true), 300)

        const change = await get('changes?since=-1', changeController.signal)

        await Promise.all([refresh(), refreshShizukuOverview()])

        void waitForDataChanges(
            async () => {
                await Promise.all([refresh(), refreshShizukuOverview()])
            },
            changeController.signal,
            change.version,
        )
    } finally {
        nextTick()
        clearTimeout(loadIndicatorTimer)
    }
})

onUnmounted(() => {
    changeController.abort()
})

async function refresh() {
    if (refreshing.value) {
        refreshPending = true

        return
    }

    refreshing.value = true

    try {
        do {
            refreshPending = false

            const requestedFolderId = folderId.value

            if (
                typeof requestedFolderId != 'string' ||
                !/^\d+$/.test(requestedFolderId) ||
                !Number.isSafeInteger(Number(requestedFolderId)) ||
                Number(requestedFolderId) <= 0
            ) {
                console.error(
                    `Invalid folder ID in route: ${String(requestedFolderId)}`,
                )

                await router.replace('/folders')

                return
            }

            const response = await get(`folders/${requestedFolderId}`)

            if (requestedFolderId !== folderId.value) {
                refreshPending = true
                continue
            }

            pendingFileActions.value.forEach(({ action, item }, id) => {
                let file = _.find(response.folder.Files, { Id: id })

                if (!file) {
                    file = { ...item }
                    response.folder.Files.push(file)
                } else if (action == 'archive' || action == 'restore') {
                    file.Archived = item.Archived
                } else if (action == 'rename') file.Name = item.Name
            })

            folder.value = response.folder
        } while (refreshPending)
    } finally {
        refreshing.value = false
    }
}

function _destroy(file) {
    _.remove(folder.value.Files, file)

    if (archivedFiles.value.length == 0) mode.value = 'tracked'
}

function _restore(file) {
    const restoredFile = _.find(folder.value.Files, { Id: file.Id })

    if (restoredFile) restoredFile.Archived = false

    if (archivedFiles.value.length == 0) mode.value = 'tracked'
}

function _updateStart(file, action) {
    const currentFile = _.find(folder.value.Files, { Id: file.Id }) ?? file

    pendingFileActions.value.set(file.Id, {
        action,
        item: { ...currentFile },
    })
}

async function _updateEnd(file) {
    pendingFileActions.value.delete(file.Id)

    await refresh()

    if (archivedFiles.value.length == 0) mode.value = 'tracked'
}

function _rename(file, newName) {
    const renamedFile = _.find(folder.value.Files, { Id: file.Id })

    if (renamedFile) renamedFile.Name = newName
}
</script>
