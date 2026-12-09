<template>
    <list-link-scroller v-slot="{ item: folder }" :list="folders">
        <list-link
            :id="folder.Id"
            :name="folder.Name"
            :path="folder.Path"
            :archived="folder.Archived"
            :restorable="folder.IsRestorable"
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
            @destroy="$emit('destroy', folder)"
            @archive="$emit('archive', folder)"
            @restore="$emit('restore', folder)"
            @restore-start="$emit('restore-start', folder)"
            @restore-end="$emit('restore-end', folder)"
            @rename="$emit('rename', folder, $event)"
        />
    </list-link-scroller>
</template>

<script setup>
import { faFolderClosed, faFolderOpen } from '@fortawesome/free-solid-svg-icons'
import ListLinkScroller from './list-link-scroller.vue'
import ListLink from './list-link.vue'

defineProps({
    folders: {
        type: Array,
        required: true,
    },
})

defineEmits([
    'destroy',
    'archive',
    'restore',
    'restore-start',
    'restore-end',
    'rename',
])
</script>
