<template>
    <recycle-scroller
        v-slot="{ item }"
        class="-my-2 min-h-0 w-full flex-1 pt-2 pb-1"
        :items="list"
        :item-size="44"
        key-field="Id"
    >
        <slot :item="item" />
    </recycle-scroller>
</template>

<script setup>
import { RecycleScroller } from 'vue-virtual-scroller'

defineProps({
    list: {
        type: Array,
        required: true,
    },
})
</script>
