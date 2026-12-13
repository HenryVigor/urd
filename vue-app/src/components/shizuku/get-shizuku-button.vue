<template>
    <icon-button
        :icon="faUpRightFromSquare"
        href="https://shizuku.rikka.app/download/"
        icon-class="text-xl text-blue-800"
        class="!h-8 w-fit text-sm"
    >
        Get Shizuku
    </icon-button>
</template>

<script setup>
import { faUpRightFromSquare } from '@fortawesome/free-solid-svg-icons'
import IconButton from '@/components/icon-button.vue'
</script>
