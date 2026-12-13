<template>
    <component
        :is="is"
        :href="href"
        :to="to"
        :disabled="disabled"
        class="flex h-10 shrink-0 items-center justify-center gap-1 rounded
            border font-semibold"
        :class="[
            $slots.default ? 'px-2' : 'w-10',
            disabled ? 'opacity-25' : '',
        ]"
        @click="_click"
    >
        <font-awesome-icon :icon="icon" :spin="spin" :class="iconClass" />
        <slot />
    </component>
</template>

<script setup>
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import { computed } from 'vue'

const props = defineProps({
    href: {
        type: String,
        default: null,
    },
    to: {
        type: [String, Object],
        default: '',
    },
    icon: {
        type: Object,
        required: true,
    },
    spin: Boolean,
    disabled: Boolean,
    iconClass: {
        type: [String, Array],
        default: '',
    },
})

const emit = defineEmits(['click'])

const is = computed(() => {
    if (props.disabled) return 'button'

    if (props.href) return 'a'

    return 'router-link'
})

async function _click(event) {
    if (props.disabled) return

    emit('click')

    if (!props.href || !window.HybridWebView) return

    event.preventDefault()

    try {
        const url = new URL(props.href, window.location.href)

        if (url.protocol != 'http:' && url.protocol != 'https:') {
            throw new Error('Only HTTP and HTTPS links can be opened.')
        }

        await window.HybridWebView.InvokeDotNet('OpenExternalUrl', [url.href])
    } catch (error) {
        console.error('Could not open external link:', error)
    }
}
</script>
