<template>
    <list-link-scroller v-slot="{ item: file }" :list="files">
        <list-link
            :key="file.Id"
            :id="file.Id"
            :name="file.Name"
            :path="file.Path"
            :archived="file.Archived"
            :restorable="file.IsRestorable"
            :pending-action="pendingActions.get(file.Id)?.action"
            :complete-update="(action) => props.completeUpdate(file, action)"
            :current-icon="faFileLines"
            :archived-icon="faFileZipper"
            route-prefix="files"
            :state="{ file: { ...pick(file), Folder: folderState } }"
            hide-archive-button
            :hide-restore-button="folder.Archived"
            :needs-shizuku="folder.NeedsShizuku"
            :shizuku-status="shizukuStatus"
            @destroy="$emit('destroy', file)"
            @restore="$emit('restore', file)"
            @rename="$emit('rename', file, $event)"
            @update-start="$emit('update-start', file, $event)"
        />
    </list-link-scroller>
</template>

<script setup>
import { faFileLines, faFileZipper } from '@fortawesome/free-solid-svg-icons'
import { computed } from 'vue'
import ListLinkScroller from './list-link-scroller.vue'
import ListLink from './list-link.vue'

const props = defineProps({
    files: {
        type: Array,
        required: true,
    },
    folder: {
        type: Object,
        default: null,
    },
    pendingActions: {
        type: Map,
        default: () => new Map(),
    },
    completeUpdate: {
        type: Function,
        required: true,
    },
    shizukuStatus: {
        type: Object,
        default: null,
    },
})

defineEmits(['destroy', 'restore', 'rename', 'update-start'])

const pick = ({ Id, Name, Path, Archived }) => ({ Id, Name, Path, Archived })

const folderState = computed(() => (props.folder ? pick(props.folder) : null))
</script>
