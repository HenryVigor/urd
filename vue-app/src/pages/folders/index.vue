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
        </template>

        <template #header-right>
            <font-awesome-icon
                v-if="mode == 'archived'"
                :icon="faBoxOpen"
                class="text-3xl text-gray-600"
            />

            <template v-else>
                <icon-button
                    :icon="faKey"
                    icon-class="text-xl text-blue-800"
                    class="!size-8"
                    aria-label="Shizuku access"
                    title="Shizuku access"
                    @click="openShizukuModal"
                />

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
                    @click="newFolder"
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
                @destroy="_destroy"
                @restore="_restore"
                @rename="_rename"
                @update-start="_updateStart"
                :complete-update="_updateEnd"
            />
        </template>

        <template v-else>
            <modal v-model="showShizukuModal" title="Shizuku access">
                <template #header-left>
                    <icon-button
                        :icon="faCircleLeft"
                        icon-class="text-xl text-blue-800"
                        class="!size-8"
                        @click="showShizukuModal = false"
                    />
                    <div class="text-lg font-semibold">
                        Test protected folder access
                    </div>
                </template>

                <template #header-right>
                    <icon-button
                        :icon="shizukuStatusLoading ? faSpinner : faRotate"
                        :disabled="shizukuStatusLoading"
                        :spin="shizukuStatusLoading"
                        icon-class="text-lg text-blue-800"
                        class="!size-8"
                        @click="refreshShizukuStatus"
                    />
                </template>

                <p>
                    Start Shizuku, grant Urd access, then test a folder inside
                    Android/data. This probe only lists entries and reads one
                    byte; it does not change saves.
                </p>

                <p v-if="shizukuStatus" class="text-sm">
                    Status: {{ shizukuStatus.status }}
                    <span v-if="shizukuStatus.message">
                        — {{ shizukuStatus.message }}
                    </span>
                </p>

                <label for="shizuku-path" class="text-sm font-semibold">
                    Folder path
                </label>
                <input
                    id="shizuku-path"
                    v-model="shizukuPath"
                    class="w-full rounded border px-2 py-1"
                    placeholder="/storage/emulated/0/Android/data/org.dolphinemu.dolphinemu/files"
                    spellcheck="false"
                />

                <div class="flex flex-wrap gap-2">
                    <button
                        class="rounded bg-blue-800 px-3 py-2 text-white
                            disabled:opacity-50"
                        :disabled="
                            shizukuActionBusy || !shizukuStatus?.supported
                        "
                        @click="requestShizukuPermission"
                    >
                        Request permission
                    </button>
                    <button
                        class="rounded bg-green-700 px-3 py-2 text-white
                            disabled:opacity-50"
                        :disabled="
                            shizukuActionBusy ||
                            shizukuStatus?.status !== 'ready' ||
                            !shizukuPath.trim()
                        "
                        @click="probeShizukuFolder"
                    >
                        {{ shizukuActionBusy ? 'Working...' : 'Test folder' }}
                    </button>
                    <button
                        v-if="shizukuProbeResult"
                        class="rounded bg-blue-800 px-3 py-2 text-white
                            disabled:opacity-50"
                        :disabled="
                            shizukuActionBusy ||
                            shizukuStatus?.status !== 'ready'
                        "
                        @click="trackShizukuFolder"
                    >
                        Track this folder
                    </button>
                </div>

                <div
                    v-if="
                        shizukuProbeResult?.entries?.some(
                            (entry) => entry.directory,
                        )
                    "
                    class="flex flex-wrap gap-2"
                >
                    <button
                        v-for="entry in shizukuProbeResult.entries.filter(
                            (item) => item.directory,
                        )"
                        :key="entry.name"
                        class="rounded border px-3 py-2"
                        :disabled="shizukuActionBusy"
                        @click="browseShizukuDirectory(entry.name)"
                    >
                        Open {{ entry.name }}
                    </button>
                </div>

                <p
                    v-if="shizukuError"
                    class="text-sm text-red-700"
                    role="alert"
                >
                    {{ shizukuError }}
                </p>

                <pre
                    v-if="shizukuProbeResult"
                    class="max-h-64 overflow-auto rounded bg-gray-100 p-2
                        text-xs"
                    >{{ JSON.stringify(shizukuProbeResult, null, 2) }}</pre>
            </modal>

            <folder-link-scroller
                v-if="trackedFolders.length"
                :folders="trackedFolders"
                :pending-actions="pendingFolderActions"
                @archive="_archive"
                @rename="_rename"
                @update-start="_updateStart"
                :complete-update="_updateEnd"
            />

            <button v-else @click="newFolder" class="h-full w-full">
                <load-indicator
                    :icon="faFolderPlus"
                    message="Tap to track a folder"
                />
            </button>
        </template>
    </layout>
</template>

<script setup>
import { faFolder } from '@fortawesome/free-regular-svg-icons'
import {
    faBoxOpen,
    faCircleInfo,
    faCircleLeft,
    faFolderPlus,
    faKey,
    faRotate,
    faSpinner,
} from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import _ from 'lodash'
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import FolderLinkScroller from '@/components/folder-link-scroller.vue'
import IconButton from '@/components/icon-button.vue'
import LoadIndicator from '@/components/load-indicator.vue'
import Modal from '@/components/modal.vue'
import Layout from '@/layouts/layout.vue'
import { get, post, waitForDataChanges } from '@/util/helpers'
import 'vue-virtual-scroller/dist/vue-virtual-scroller.css'

const route = useRoute()
const folders = ref(null)
const refreshing = ref(false)
const mode = ref(route.query.mode ?? 'tracked')
const longLoad = ref(false)
const pendingFolderActions = ref(new Map())
const addingFolder = ref(false)
const showShizukuModal = ref(false)
const shizukuStatus = ref(null)
const shizukuStatusLoading = ref(false)
const shizukuActionBusy = ref(false)
const shizukuPath = ref(
    '/storage/emulated/0/Android/data/org.dolphinemu.dolphinemu/files',
)
const shizukuProbeResult = ref(null)
const shizukuError = ref('')

const trackedFolders = computed(() => {
    return _.filter(folders.value, { Archived: false })
})
const archivedFolders = computed(() => {
    return _.filter(folders.value, { Archived: true })
})

let refreshPending = false
const changeController = new AbortController()

onMounted(async () => {
    let loadIndicatorTimer

    try {
        loadIndicatorTimer = setTimeout(() => (longLoad.value = true), 300)

        const change = await get('changes?since=-1', changeController.signal)

        await refresh()

        void waitForDataChanges(
            refresh,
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

function openShizukuModal() {
    showShizukuModal.value = true
    void refreshShizukuStatus()
}

async function refreshShizukuStatus() {
    if (shizukuStatusLoading.value) return

    shizukuStatusLoading.value = true
    shizukuError.value = ''

    try {
        shizukuStatus.value = await get('shizuku/status')
    } catch (error) {
        shizukuError.value = error.message
    } finally {
        shizukuStatusLoading.value = false
    }
}

async function requestShizukuPermission() {
    if (shizukuActionBusy.value) return

    shizukuActionBusy.value = true
    shizukuError.value = ''

    try {
        shizukuStatus.value = await post('shizuku/permission', {})
    } catch (error) {
        shizukuError.value = error.message
    } finally {
        shizukuActionBusy.value = false
    }
}

async function probeShizukuFolder() {
    if (shizukuActionBusy.value) return

    shizukuActionBusy.value = true
    shizukuError.value = ''
    shizukuProbeResult.value = null

    try {
        shizukuProbeResult.value = await post('shizuku/probe', {
            path: shizukuPath.value,
        })
    } catch (error) {
        shizukuError.value = error.message
    } finally {
        shizukuActionBusy.value = false
    }
}

function browseShizukuDirectory(name) {
    shizukuPath.value = `${shizukuPath.value.replace(/\/+$/, '')}/${name}`
    void probeShizukuFolder()
}

async function trackShizukuFolder() {
    if (shizukuActionBusy.value) return

    shizukuActionBusy.value = true
    shizukuError.value = ''

    try {
        const pathParts = shizukuPath.value.split('/').filter(Boolean)
        const name = pathParts[pathParts.length - 1]

        if (!name) throw new Error('Enter a folder path first.')

        await post('folders', { name, path: shizukuPath.value })
        showShizukuModal.value = false
        await refresh()
    } catch (error) {
        shizukuError.value = error.message
    } finally {
        shizukuActionBusy.value = false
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
        } while (refreshPending)

        if (mode.value == 'archived' && archivedFolders.value.length == 0) {
            mode.value = 'tracked'
        }
    } finally {
        refreshing.value = false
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
