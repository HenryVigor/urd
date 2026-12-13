import { computed, ref } from 'vue'
import { get } from '@/util/helpers'

export function useShizukuOverview() {
    const folders = ref([])
    const status = ref(null)
    let statusRequest = null

    const trackedNeedsShizuku = computed(() => {
        return folders.value.some(
            (folder) => !folder.Archived && folder.NeedsShizuku,
        )
    })

    function setFolders(value) {
        folders.value = value ?? []
    }

    async function refreshStatus() {
        if (statusRequest) return statusRequest

        statusRequest = get('shizuku/status')
            .then((result) => {
                status.value = result
            })
            .catch((error) => {
                console.error('Failed to refresh Shizuku status:', error)
            })
            .finally(() => {
                statusRequest = null
            })

        return statusRequest
    }

    async function refresh() {
        const [refreshedFolders] = await Promise.all([
            get('folders'),
            refreshStatus(),
        ])

        setFolders(refreshedFolders)
    }

    return {
        status,
        trackedNeedsShizuku,
        setFolders,
        refreshStatus,
        refresh,
    }
}
