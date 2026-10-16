<template>
    <router-link
        :to="`/folders/${file?.FolderId}`"
        class="rounded border font-bold"
    >
        Back to folder
    </router-link>

    <div>{{ file }}</div>
</template>

<script setup>
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { get } from '@/util/helpers'

const file = ref(null)

onMounted(async () => {
    try {
        file.value = (await get(`files/${useRoute().params.id}`)).file
    } catch {}
})
</script>
