<!-- TODO: Add an indicator for whether the head diff is being displayed -->
<template>
    <modal v-model="open" title="Rename Branch" class="max-h-5/6">
        <template #header-left>
            <icon-button
                :icon="faCircleLeft"
                icon-class="text-xl text-blue-800"
                class="!size-8"
                @click="close"
            />

            <div class="font-semibold text-lg">Backup Info</div>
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

        <div class="text-sm text-gray-700 italic text-right shrink-0">
            {{ date }}
        </div>

        <textarea
            v-if="mode == 'edit'"
            :ref="setMessageInput"
            v-model="form.message"
            placeholder="Enter a message for this backup"
            class="w-full bg-gray-50 min-h-20 overflow-y-auto px-2 py-1 border
                rounded placeholder:text-gray-600 resize-none"
        />

        <div
            v-else
            class="whitespace-pre-line min-h-20 overflow-y-auto shadow-xs
                bg-gray-50 p-1 rounded mb-2"
        >
            <div v-if="diff?.Message">{{ diff?.Message }}</div>

            <div v-else class="text-gray-600 italic">
                No message for this backup
            </div>
        </div>

        <div v-if="mode != 'edit'" class="flex justify-end gap-2 items-center">
            <template v-if="mode == ''">
                <icon-button
                    :icon="faRotateLeft"
                    :disabled="diff?.Id == headDiffId || updating"
                    icon-class="text-xl text-green-700"
                    class="w-fit !h-8 text-sm"
                    @click="mode = 'rollback'"
                >
                    Roll Back
                </icon-button>
            </template>

            <template v-else-if="mode == 'rollback'">
                <div class="text-xs italic text-red-400">
                    Roll back to this backup? This will overwrite the tracked
                    file. Ensure it is saved and not open anywhere else.
                </div>

                <icon-button
                    :icon="faXmark"
                    icon-class="text-xl text-red-400"
                    class="w-fit !h-8 text-sm"
                    @click="mode = ''"
                >
                    Cancel
                </icon-button>

                <icon-button
                    :icon="rollingBack ? faSpinner : faCheck"
                    icon-class="text-xl text-green-700"
                    :disabled="updating || !rollbackConfirmReady"
                    :spin="rollingBack"
                    class="w-fit !h-8 text-sm"
                    @click="rollBack"
                >
                    Roll Back
                </icon-button>
            </template>
        </div>
    </modal>
</template>

<script setup>
import {
    faCheck,
    faCircleLeft,
    faPencilAlt,
    faRotateLeft,
    faSpinner,
    faXmark,
} from '@fortawesome/free-solid-svg-icons'
import moment from 'moment'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import IconButton from '@/components/icon-button.vue'
import Modal from '@/components/modal.vue'
import { patch, post } from '@/util/helpers.ts'

defineProps({
    headDiffId: {
        type: Number,
        required: true,
    },
})

const emit = defineEmits(['update', 'rollBack'])
const diff = defineModel({ default: null })

const mode = ref('')
const rollingBack = ref(false)
const editing = ref(false)

const updating = computed(() => rollingBack.value || editing.value)

const rollbackConfirmReady = ref(false)
let rollbackConfirmTimer = null

watch(
    mode,
    () => {
        clearTimeout(rollbackConfirmTimer)
        rollbackConfirmReady.value = false

        if (mode.value == 'rollback') {
            rollbackConfirmTimer = setTimeout(() => {
                rollbackConfirmReady.value = true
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

onBeforeUnmount(() => clearTimeout(rollbackConfirmTimer))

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

async function rollBack() {
    if (updating.value) return

    rollingBack.value = true

    try {
        await post('diffs/roll-back', { diffId: diff.value.Id })

        emit('rollBack', diff.value)
    } catch (e) {
        console.error(`An error occurred while rolling back: ${e}`)
    } finally {
        rollingBack.value = false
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
