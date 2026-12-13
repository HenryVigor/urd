<template>
    <list-link-scroller v-slot="{ item: folder }" :list="folders">
        <list-link
            :key="folder.Id"
            :id="folder.Id"
            :name="folder.Name"
            :path="folder.Path"
            :archived="folder.Archived"
            :restorable="folder.IsRestorable"
            :pending-action="pendingActions.get(folder.Id)?.action"
            :complete-update="(action) => props.completeUpdate(folder, action)"
            :current-icon="faFolderOpen"
            :archived-icon="faFolderClosed"
            route-prefix="folders"
            :state="{
                folder: {
                    Id: folder.Id,
                    Name: folder.Name,
                    Path: folder.Path,
                    Archived: folder.Archived,
                },
            }"
            :needs-shizuku="folder.NeedsShizuku"
            :shizuku-status="shizukuStatus"
            @destroy="$emit('destroy', folder)"
            @archive="$emit('archive', folder)"
            @restore="$emit('restore', folder)"
            @rename="$emit('rename', folder, $event)"
            @update-start="$emit('update-start', folder, $event)"
        />
    </list-link-scroller>
</template>

<script setup>
import { faFolderClosed, faFolderOpen } from '@fortawesome/free-solid-svg-icons'
import ListLinkScroller from './list-link-scroller.vue'
import ListLink from './list-link.vue'

const props = defineProps({
    folders: {
        type: Array,
        required: true,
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

defineEmits(['destroy', 'archive', 'restore', 'rename', 'update-start'])
</script>
