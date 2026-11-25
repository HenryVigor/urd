<template>
    <div class="flex h-screen flex-col">
        <div
            class="flex h-15 items-center justify-between gap-1 rounded-b p-2
                shadow"
        >
            <div class="flex min-w-0 items-center gap-1">
                <slot name="header-left" />
            </div>

            <div class="flex shrink-0 items-center gap-1">
                <slot name="header-right" />
            </div>
        </div>

        <div class="flex min-h-0 grow" :class="{ 'p-2': !noPadding }">
            <slot />
        </div>
    </div>
</template>

<script setup>
defineProps({
    noPadding: Boolean,
})
</script>
