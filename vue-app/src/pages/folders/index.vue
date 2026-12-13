<template>
    <layout>
        <template #header-left>
            <icon-button
                v-if="mode == 'archived'"
                :icon="faCircleLeft"
                icon-class="text-2xl text-blue-800"
                @click="mode = 'tracked'"
            />

            <icon-button
                v-else
                to="/about"
                :icon="faCircleInfo"
                icon-class="text-2xl text-blue-800"
            />

            <div class="px-1 text-2xl">{{ headerText }}</div>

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
                class="text-3xl text-gray-600"
            />

            <template v-else>
                <icon-button
                    v-if="archivedFolders.length"
                    :icon="faBoxOpen"
                    icon-class="text-xl text-gray-600"
                    @click="mode = 'archived'"
                >
                    Show Archived Folders
                </icon-button>

                <icon-button
                    :icon="addingFolder ? faSpinner : faFolderPlus"
                    :disabled="addingFolder"
                    :spin="addingFolder"
                    :icon-class="[
                        'text-2xl',
                        addingFolder ? 'text-gray-500' : 'text-blue-800',
                    ]"
                    @pointerdown="addFolderPointerDown"
                    @pointerup="addFolderPointerUp"
                >
                    Track folder
                </icon-button>
            </template>
        </template>

        <template v-if="folders == null">
            <load-indicator
                v-if="longLoad"
                :icon="faFolder"
                message="Loading folders..."
                flip
                class="m-auto"
            />
        </template>

        <template v-else-if="mode == 'archived'">
            <folder-link-scroller
                v-if="archivedFolders.length"
                :folders="archivedFolders"
                :pending-actions="pendingFolderActions"
                :complete-update="_updateEnd"
                :shizuku-status="shizukuStatus"
                @destroy="_destroy"
                @restore="_restore"
                @rename="_rename"
                @update-start="_updateStart"
            />
        </template>

        <template v-else>
            <folder-link-scroller
                v-if="trackedFolders.length"
                :folders="trackedFolders"
                :pending-actions="pendingFolderActions"
                :complete-update="_updateEnd"
                :shizuku-status="shizukuStatus"
                @archive="_archive"
                @rename="_rename"
                @update-start="_updateStart"
            />

            <button
                v-else
                class="h-full w-full"
                @pointerdown="addFolderPointerDown"
                @pointerup="addFolderPointerUp"
            >
                <load-indicator
                    :icon="faFolderPlus"
                    message="Tap to track a folder"
                />
            </button>
        </template>

        <add-shizuku-folder-modal
            v-if="shizukuStatus"
            v-model="showAddShizukuFolderModal"
            :shizuku-status="shizukuStatus"
        />
    </layout>
</template>

<script setup>
import { faFolder } from '@fortawesome/free-regular-svg-icons'
import {
    faBoxOpen,
    faCircleInfo,
    faCircleLeft,
    faFolderPlus,
    faSpinner,
} from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import _ from 'lodash'
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import FolderLinkScroller from '@/components/folder-link-scroller.vue'
import IconButton from '@/components/icon-button.vue'
import LoadIndicator from '@/components/load-indicator.vue'
import AddShizukuFolderModal from '@/components/shizuku/add-shizuku-folder-modal.vue'
import ShizukuStatusIndicator from '@/components/shizuku/shizuku-status-indicator.vue'
import Layout from '@/layouts/layout.vue'
import { get, post, waitForDataChanges } from '@/util/helpers'
import 'vue-virtual-scroller/dist/vue-virtual-scroller.css'
import { useShizukuOverview } from '@/util/use-shizuku-overview'

const route = useRoute()
const folders = ref(null)
const refreshing = ref(false)
const mode = ref(route.query.mode ?? 'tracked')
const longLoad = ref(false)
const pendingFolderActions = ref(new Map())
const addingFolder = ref(false)
const showAddShizukuFolderModal = ref(false)
const {
    status: shizukuStatus,
    trackedNeedsShizuku,
    setFolders: setShizukuFolders,
    refreshStatus: refreshShizukuStatus,
} = useShizukuOverview()

const trackedFolders = computed(() => {
    return _.filter(folders.value, { Archived: false })
})
const archivedFolders = computed(() => {
    return _.filter(folders.value, { Archived: true })
})

const archivedNeedsShizuku = computed(() => {
    return _.some(archivedFolders.value, { NeedsShizuku: true })
})
const alwaysShowShizukuIndicator = computed(() => {
    return (
        (mode.value == 'tracked' && trackedNeedsShizuku.value) ||
        (mode.value == 'archived' && archivedNeedsShizuku.value)
    )
})

let refreshPending = false
const changeController = new AbortController()

onMounted(async () => {
    let loadIndicatorTimer

    try {
        void refreshShizukuStatus()
        loadIndicatorTimer = setTimeout(() => (longLoad.value = true), 300)

        const change = await get('changes?since=-1', changeController.signal)

        await refresh()

        void waitForDataChanges(
            async () => {
                await refresh()
                await refreshShizukuStatus()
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

const headerText = computed(() => {
    return mode.value == 'archived' ? 'Archived Folders' : 'Tracked Folders'
})

async function newFolder() {
    if (addingFolder.value) return

    const picked = await get('folders/pick')

    if (picked.cancelled) return

    addingFolder.value = true

    try {
        await post('folders', { name: picked, path: picked })
    } finally {
        addingFolder.value = false
    }
}

async function refresh() {
    if (refreshing.value) {
        refreshPending = true

        return
    }

    refreshing.value = true

    try {
        do {
            refreshPending = false

            const refreshedFolders = await get('folders')

            pendingFolderActions.value.forEach(({ action, item }, id) => {
                let folder = _.find(refreshedFolders, { Id: id })

                if (!folder) {
                    folder = { ...item }
                    refreshedFolders.push(folder)
                } else if (action == 'archive' || action == 'restore') {
                    folder.Archived = item.Archived
                } else if (action == 'rename') folder.Name = item.Name
            })

            folders.value = refreshedFolders
            setShizukuFolders(refreshedFolders)
        } while (refreshPending)

        if (mode.value == 'archived' && archivedFolders.value.length == 0) {
            mode.value = 'tracked'
        }
    } finally {
        refreshing.value = false
    }
}

let addFolderButtonTimer = null
let addFolderButtonLongPress = false

function addFolderPointerDown() {
    if (shizukuStatus.value?.supported) {
        addFolderButtonTimer = setTimeout(() => {
            addFolderButtonLongPress = true
            showAddShizukuFolderModal.value = true
        }, 500)
    }
}

async function addFolderPointerUp() {
    clearTimeout(addFolderButtonTimer)

    try {
        if (!addFolderButtonLongPress) await newFolder()
    } finally {
        addFolderButtonLongPress = false
    }
}

function _destroy(folder) {
    _.remove(folders.value, folder)

    if (archivedFolders.value.length == 0) mode.value = 'tracked'
}

function _archive(folder) {
    const archivedFolder = _.find(folders.value, { Id: folder.Id })

    if (archivedFolder) archivedFolder.Archived = true
}

function _restore(folder) {
    const restoredFolder = _.find(folders.value, { Id: folder.Id })

    if (restoredFolder) restoredFolder.Archived = false

    if (archivedFolders.value.length == 0) mode.value = 'tracked'
}

function _updateStart(folder, action) {
    const currentFolder = _.find(folders.value, { Id: folder.Id }) ?? folder

    pendingFolderActions.value.set(folder.Id, {
        action,
        item: { ...currentFolder },
    })
}

async function _updateEnd(folder) {
    pendingFolderActions.value.delete(folder.Id)

    await refresh()

    if (mode.value == 'archived' && archivedFolders.value.length == 0) {
        mode.value = 'tracked'
    }
}

function _rename(folder, newName) {
    const renamedFolder = _.find(folders.value, { Id: folder.Id })

    if (renamedFolder) renamedFolder.Name = newName
}
</script>
