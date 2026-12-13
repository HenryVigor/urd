<template>
    <layout no-padding>
        <template #header-left>
            <icon-button
                :to="{
                    path: `/folders/${file.Folder.Id}`,
                    query: { mode: file.Archived ? 'archived' : 'tracked' },
                    state: {
                        folder: {
                            Id: file.Folder.Id,
                            Name: file.Folder.Name,
                            Path: file.Folder.Path,
                            Archived: file.Folder.Archived,
                        },
                    },
                }"
                :icon="faCircleLeft"
                icon-class="text-2xl text-blue-800"
            />

            <div class="min-w-0 px-1">
                <marquee class="w-full text-xl">{{ file.Name }}</marquee>

                <marquee class="w-full text-xs text-gray-600">
                    {{ systemName }}
                </marquee>
            </div>

            <shizuku-status-indicator
                v-if="shizukuStatus"
                :status="shizukuStatus"
                :tracked-needs-shizuku="trackedNeedsShizuku"
            />
        </template>

        <template #header-right>
            <font-awesome-icon
                v-if="file.Archived"
                :icon="faBoxOpen"
                class="text-3xl text-gray-600"
            />
        </template>

        <template v-if="!file.Diffs">
            <load-indicator
                v-if="longLoad"
                :icon="faFloppyDisk"
                message="Loading backups..."
                flip
                class="m-auto"
            />
        </template>

        <template v-else>
            <diff-grid
                :diffs="file.Diffs"
                :branches="file.Branches"
                :head-diff-id="file.HeadDiffId ?? null"
                :archived="file.Archived"
                class="px-2 pt-7 pb-0"
                @revert="_revert"
            />
        </template>
    </layout>
</template>

<script setup>
import { faFloppyDisk } from '@fortawesome/free-regular-svg-icons'
import { faBoxOpen, faCircleLeft } from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import DiffGrid from '@/components/diff-grid/diff-grid.vue'
import IconButton from '@/components/icon-button.vue'
import LoadIndicator from '@/components/load-indicator.vue'
import Marquee from '@/components/marquee.vue'
import ShizukuStatusIndicator from '@/components/shizuku/shizuku-status-indicator.vue'
import Layout from '@/layouts/layout.vue'
import { get, waitForDataChanges } from '@/util/helpers'
import { useShizukuOverview } from '@/util/use-shizuku-overview'

const route = useRoute()

const file = ref(window.history.state.file)
const longLoad = ref(false)
const refreshing = ref(false)
const {
    status: shizukuStatus,
    trackedNeedsShizuku,
    refresh: refreshShizukuOverview,
} = useShizukuOverview()

let refreshPending = false
const changeController = new AbortController()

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

const systemName = computed(() => {
    return file.value.Path.split('/').pop()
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

            const response = await get(`files/${route.params.id}`)

            file.value = {
                ...response.file,

                // Folder is ignored in backend json. Keep the previous value.
                Folder: file.value.Folder,
            }
        } while (refreshPending)
    } finally {
        refreshing.value = false
    }
}

function _revert(diff) {
    file.value.HeadDiffId = diff.Id
}
</script>
