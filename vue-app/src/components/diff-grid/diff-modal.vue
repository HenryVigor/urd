<template>
    <modal v-model="open" title="Rename Branch" class="max-h-5/6">
        <template #header-left>
            <icon-button
                :icon="faCircleLeft"
                icon-class="text-xl text-blue-800"
                class="!size-8"
                @click="close"
            />

            <div class="text-lg font-semibold">Backup Info</div>
        </template>

        <template #header-right>
            <div class="flex gap-2">
                <icon-button
                    v-if="mode == ''"
                    :icon="faPencilAlt"
                    :disabled="updating"
                    :spin="editing"
                    icon-class="text-lg text-yellow-500"
                    class="!size-8"
                    @click="mode = 'edit'"
                />

                <template v-else-if="mode == 'edit'">
                    <icon-button
                        :icon="faXmark"
                        icon-class="text-lg text-red-400"
                        class="!size-8"
                        @click="cancelEdit"
                    />

                    <icon-button
                        :icon="editing ? faSpinner : faCheck"
                        :disabled="updating"
                        :spin="editing"
                        :icon-class="[
                            'text-lg',
                            editing ? 'text-gray-600' : 'text-green-700',
                        ]"
                        class="!size-8"
                        @click="update"
                    />
                </template>
            </div>
        </template>

        <div
            class="flex text-sm text-gray-700 italic"
            :class="isHead ? 'justify-between' : 'justify-end'"
        >
            <div v-if="isHead">
                <font-awesome-icon :icon="faEye" />
                Active version
            </div>

            {{ date }}
        </div>

        <textarea
            v-if="mode == 'edit'"
            :ref="setMessageInput"
            v-model="form.message"
            placeholder="Enter a message for this backup"
            class="min-h-20 w-full resize-none overflow-y-auto rounded border
                bg-gray-50 px-2 py-1 placeholder:text-gray-600"
        />

        <div
            v-else
            class="mb-2 min-h-20 overflow-y-auto rounded bg-gray-50 p-1
                whitespace-pre-line shadow-xs"
        >
            <div v-if="diff?.Message">{{ diff?.Message }}</div>

            <div v-else class="text-gray-600 italic">
                No message for this backup
            </div>
        </div>

        <div v-if="mode != 'edit'" class="flex items-center justify-end gap-2">
            <template v-if="mode == ''">
                <icon-button
                    :icon="faClockRotateLeft"
                    :disabled="archived || isHead || updating"
                    icon-class="text-xl text-green-700"
                    class="!h-8 w-fit text-sm"
                    @click="mode = 'revert'"
                >
                    Revert
                </icon-button>
            </template>

            <template v-else-if="mode == 'revert'">
                <div class="text-xs text-red-400 italic">
                    Revert to this backup? This will overwrite the tracked file.
                    Ensure it is saved and not open anywhere else.
                </div>

                <icon-button
                    :icon="faXmark"
                    icon-class="text-xl text-red-400"
                    class="!h-8 w-fit text-sm"
                    @click="mode = ''"
                >
                    Cancel
                </icon-button>

                <icon-button
                    :icon="reverting ? faSpinner : faCheck"
                    icon-class="text-xl text-green-700"
                    :disabled="updating || !reversionConfirmReady"
                    :spin="reverting"
                    class="!h-8 w-fit text-sm"
                    @click="revert"
                >
                    Revert
                </icon-button>
            </template>
        </div>
    </modal>
</template>

<script setup>
import {
    faCheck,
    faCircleLeft,
    faClockRotateLeft,
    faEye,
    faPencilAlt,
    faSpinner,
    faXmark,
} from '@fortawesome/free-solid-svg-icons'
import { FontAwesomeIcon } from '@fortawesome/vue-fontawesome'
import moment from 'moment'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import IconButton from '@/components/icon-button.vue'
import Modal from '@/components/modal.vue'
import { patch, post } from '@/util/helpers.ts'

const props = defineProps({
    headDiffId: {
        type: Number,
        required: true,
    },
    archived: Boolean,
})

const emit = defineEmits(['update', 'revert'])
const diff = defineModel({ default: null })

const mode = ref('')
const reverting = ref(false)
const editing = ref(false)

const updating = computed(() => reverting.value || editing.value)

const isHead = computed(() => diff.value?.Id == props.headDiffId)

const reversionConfirmReady = ref(false)
let reversionConfirmTimer = null

watch(
    mode,
    () => {
        clearTimeout(reversionConfirmTimer)
        reversionConfirmReady.value = false

        if (mode.value == 'revert') {
            reversionConfirmTimer = setTimeout(() => {
                reversionConfirmReady.value = true
            }, 500)
        } else if (mode.value == 'edit') {
            messageInput.value?.focus()
        }
    },
    { flush: 'post' },
)

watch(diff, (newDiff) => {
    if (!newDiff) mode.value = ''

    form.value.message = diff.value?.Message ?? ''
})

onBeforeUnmount(() => clearTimeout(reversionConfirmTimer))

const open = computed({
    get: () => !!diff.value,
    set: (value) => {
        if (!value) close()
    },
})

const date = computed(() => {
    if (!diff.value) return null

    return moment(diff.value.CreatedAt).format('MMMM D, YYYY, h:mm:ss A')
})

const form = ref({
    message: '',
})

function close() {
    form.value.message = ''
    diff.value = null
    mode.value = ''
}

function cancelEdit() {
    form.value.message = diff.value?.Message ?? ''
    mode.value = ''
}

async function update() {
    if (updating.value) return

    editing.value = true

    try {
        const data = { message: form.value.message }
        await patch(`diffs/${diff.value.Id}/update`, data)

        diff.value.Message = form.value.message

        emit('update', diff.value.Id, form.value)
    } catch (e) {
        console.error(`An error occurred while updating the backup: ${e}`)
    } finally {
        editing.value = false
        mode.value = ''
    }
}

async function revert() {
    if (updating.value) return

    reverting.value = true

    try {
        await post('diffs/revert', { diffId: diff.value.Id })

        emit('revert', diff.value)
    } catch (e) {
        console.error(`An error occurred while reverting: ${e}`)
    } finally {
        reverting.value = false
        mode.value = ''
    }
}

const messageInput = ref(null)

function setMessageInput(el) {
    messageInput.value = el

    if (el) requestAnimationFrame(autoResize)
}

function autoResize() {
    const el = messageInput.value

    if (!el) return

    el.style.height = 'auto'
    const borders = el.offsetHeight - el.clientHeight
    el.style.height = `${el.scrollHeight + borders}px`
}

watch(() => form.value.message, autoResize, { flush: 'post' })
</script>
