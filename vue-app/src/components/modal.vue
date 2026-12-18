<template>
    <dialog
        ref="dialogRef"
        class="m-auto w-2/3 overflow-hidden rounded-lg shadow-xl
            backdrop:bg-black/50 open:flex open:flex-col"
        @close="close"
        @click="_backdropClicked"
    >
        <div class="flex justify-between p-2">
            <div class="flex items-center gap-2">
                <slot name="header-left" />
            </div>

            <div>
                <slot name="header-right" />
            </div>
        </div>

        <div class="flex min-h-0 flex-1 flex-col gap-2 p-4 pt-0">
            <slot />
        </div>
    </dialog>
</template>

<script setup>
import { ref, watch } from 'vue'

defineProps({
    title: {
        type: String,
        default: '',
    },
})

const open = defineModel({ default: false })
const dialogRef = ref(null)

watch(open, (open) => {
    if (open) dialogRef.value?.showModal()
    else dialogRef.value?.close()
})

function close() {
    open.value = false
}

function _backdropClicked(e) {
    if (e.target === dialogRef.value) close()
}
</script>
