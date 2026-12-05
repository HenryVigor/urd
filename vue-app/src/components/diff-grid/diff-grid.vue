<!-- TODO: Test with very long rows of data to determine whether horizontal branch label / date virtualization is necessary -->
<template>
    <div ref="scrollEl" class="w-full h-full overflow-auto">
        <div
            class="relative"
            :style="{
                width: `${colVirtualizer.getTotalSize()}px`,
                height: `${rowVirtualizer.getTotalSize()}px`,
            }"
        >
            <!-- Lines connecting diff nodes -->
            <svg
                class="absolute top-0 left-0 pointer-events-none"
                :width="colVirtualizer.getTotalSize()"
                :height="rowVirtualizer.getTotalSize()"
            >
                <path
                    v-for="edge in visibleEdges"
                    :key="edge.key"
                    :d="edgePath(edge)"
                    fill="none"
                    stroke="black"
                    stroke-width="2"
                />
            </svg>

            <branch-label
                v-for="branchLabel in branchLabels"
                :key="branchLabel.id"
                :value="branchLabel"
                @click="modalBranch = branchLabel"
            />

            <date
                v-for="date in dates"
                :key="date.key"
                :value="date"
                class="pointer-events-none"
            />

            <diff-node
                v-for="cell in visibleCells"
                :key="cell.key"
                :diff="cell.diff"
                :size="diffSize"
                :head="cell.diff.Id == headDiffId"
                class="absolute top-0 left-0"
                :style="cell.style"
                @click="modalDiff = cell.diff"
            />
        </div>

        <rename-branch-modal v-model="modalBranch" @rename="_renameBranch" />

        <diff-modal
            v-model="modalDiff"
            :head-diff-id="headDiffId"
            @rollBack="$emit('rollBack', $event)"
            @update="_updateDiff"
        />
    </div>
</template>

<script setup>
import { useVirtualizer } from '@tanstack/vue-virtual'
import _ from 'lodash'
import moment from 'moment'
import { computed, ref } from 'vue'
import BranchLabel from './branch-label.vue'
import Date from './date.vue'
import DiffModal from './diff-modal.vue'
import DiffNode from './diff-node.vue'
import RenameBranchModal from './rename-branch-modal.vue'

const props = defineProps({
    diffs: {
        type: Array,
        required: true,
    },
    branches: {
        type: Array,
        required: true,
    },
    headDiffId: {
        type: [Number, null],
        required: true,
    },
})

defineEmits(['update', 'rollBack'])

const diffSize = 40 // Diameter of visual diff node
const cellWidth = 40 // Width of full diff cell
const cellHeight = 52 // Height of full diff cell
const cellGap = 16 // Space between cells
const cellStrideX = cellWidth + cellGap
const cellStrideY = cellHeight + cellGap

const scrollEl = ref(null)

const modalBranch = ref(null)
const modalDiff = ref(null)

const diffsArrayWithSpacers = computed(() => {
    if (!props.diffs.length || !props.branches.length) return []

    let data = mapDiffsToBranchDataObjects()
    data = getSortableBranchData(data)
    data = sortBranches(data)
    data = positionBranches(data)

    return data
})

const diffsArray = computed(() => {
    // Remove spacers
    return diffsArrayWithSpacers.value.map((row) => ({
        key: row.ids[0],
        diffs: row.diffs.map((diff) => (diff && !diff.spacer ? diff : null)),
    }))
})

const branchLabels = computed(() => {
    const value = []

    virtualRows.value.forEach(({ index: iRow }) => {
        const row = diffsArrayWithSpacers.value[iRow]

        if (!row) return

        row.diffs.forEach((diff, iDiff) => {
            if (!diff || diff.spacer) return

            const previousDiff = row.diffs[iDiff - 1]

            if (iDiff != 0 && !previousDiff.spacer) return

            // Get branch info
            const branch = _.find(props.branches, { FirstDiffId: diff.Id })

            // Name
            const name = branch ? branch.Name : ''

            // Slide limit
            let i = iDiff + 1

            while (true) {
                const cell = row.diffs[i]

                if (!cell || cell.spacer) break

                i++
            }

            const slideLimit = (i - iDiff - 1) * cellStrideX

            // Width
            for (; !row.diffs[i] && i < row.diffs.length; i++) {}

            const extendsToEnd = i == row.diffs.length
            const width = extendsToEnd
                ? `calc(100% - ${iDiff * cellStrideX}px)`
                : `${(i - iDiff) * cellStrideX}px`

            value.push({
                id: branch.Id,
                name,
                slideLimit,
                extendsToEnd,
                rightPadding: extendsToEnd ? cellGap / 2 : 0,
                style: {
                    width,
                    left: `${iDiff * cellStrideX}px`,
                    top: `${iRow * cellStrideY - 27}px`,
                },
            })
        })
    })

    return value
})

const dates = computed(() => {
    const value = []

    virtualRows.value.forEach(({ index: iRow }) => {
        const row = diffsArrayWithSpacers.value[iRow]

        if (!row) return

        // Get days in row
        for (let i = 0; i < row.diffs.length;) {
            const diff = row.diffs[i]

            if (!diff || diff.spacer) {
                i++
                continue
            }

            // Get next day
            const date = moment(row.diffs[i].CreatedAt)
            const dateStart = i++

            do {
                const diff = row.diffs[i]

                if (
                    !diff ||
                    diff.spacer ||
                    !moment(row.diffs[i].CreatedAt).isSame(date, 'day')
                ) {
                    value.push({
                        key: row.diffs[dateStart].Id,
                        date,
                        slideLimit: (i - dateStart - 1) * cellStrideX,
                        style: {
                            width: `calc(100% - ${dateStart * cellStrideX}px)`,
                            left: `${dateStart * cellStrideX}px`,
                            top: `${iRow * cellStrideY - 15}px`,
                        },
                    })

                    break
                }

                i++
            } while (true)
        }
    })

    return value
})

const graph = computed(() => {
    const grid = diffsArray.value
    const cells = new Map()

    grid.forEach((row, r) =>
        row.diffs.forEach((diff, c) => {
            if (!diff) return

            cells.set(diff.Id, { diff, r, c })
        }),
    )

    const branchStarts = new Set(
        Object.values(props.branches ?? {}).map((b) => b.FirstDiffId),
    )

    const edges = []

    for (const { diff, r, c } of cells.values()) {
        const parent = cells.get(diff.ParentId)

        if (!parent) continue

        edges.push({
            key: diff.Id,
            from: parent,
            to: { r, c },
            branchStart: branchStarts.has(diff.Id),
        })
    }

    const columnCount = _.max(grid.map((row) => row.diffs.length)) ?? 0

    return { edges, columnCount }
})

const colVirtualizer = useVirtualizer(
    computed(() => ({
        horizontal: true,
        count: graph.value.columnCount,
        getScrollElement: () => scrollEl.value,
        estimateSize: () => cellWidth,
        gap: cellGap,
        overscan: 5,
    })),
)

const rowVirtualizer = useVirtualizer(
    computed(() => ({
        count: diffsArray.value.length,
        getScrollElement: () => scrollEl.value,
        estimateSize: () => cellHeight,
        gap: cellGap,
        overscan: 5,
    })),
)

const virtualCols = computed(() => colVirtualizer.value.getVirtualItems())
const virtualRows = computed(() => rowVirtualizer.value.getVirtualItems())

const visibleCells = computed(() => {
    const cells = []

    for (const row of virtualRows.value) {
        for (const col of virtualCols.value) {
            const diff = cellAt(row.index, col.index)

            if (!diff) continue

            cells.push({
                key: `${row.key}-${col.key}`,
                diff,
                style: { left: `${col.start}px`, top: `${row.start}px` },
            })
        }
    }

    return cells
})

const visibleEdges = computed(() => {
    const rows = virtualRows.value
    const cols = virtualCols.value

    if (!rows.length || !cols.length) return []

    const r0 = rows[0].index
    const r1 = rows.at(-1).index
    const c0 = cols[0].index
    const c1 = cols.at(-1).index

    return graph.value.edges.filter(({ from, to }) => {
        return (
            Math.max(from.r, to.r) >= r0 &&
            Math.min(from.r, to.r) <= r1 &&
            Math.max(from.c, to.c) >= c0 &&
            Math.min(from.c, to.c) <= c1
        )
    })
})

function mapDiffsToBranchDataObjects() {
    const diffsById = new Map(
        Object.values(props.diffs).map((diff) => [diff.Id, diff]),
    )

    return Object.values(props.branches).map((branch) => {
        const branchDiffs = []
        let next = branch.TipDiffId

        while (next != null) {
            const diff = diffsById.get(next)

            branchDiffs.push(diff)

            if (diff.Id == branch.FirstDiffId) break

            next = diff.ParentId
        }

        return {
            id: branch.Id,
            diffs: branchDiffs.reverse(),
            offset: 0,
            parentBranch: -1,
            generation: 1,
        }
    })
}

function getSortableBranchData(data) {
    for (let i = 1; i < data.length; i++) {
        // Each row starting with the second
        const parentId = data[i].diffs[0].ParentId

        for (let ii = i - 1; ii >= 0; ii--) {
            // Each previous row
            const parentNodeX = _.findIndex(
                data[ii].diffs,
                (diff) => diff.Id == parentId,
            )

            if (parentNodeX > -1) {
                data[i].offset = parentNodeX + data[ii].offset + 1
                data[i].parentBranch = data[ii].id
                data[i].generation = data[ii].generation + 1
                break
            }
        }
    }

    return data
}

function sortBranches(data) {
    let sorted = []

    let gen = _.maxBy(data, (branch) => branch.generation).generation

    for (; gen > 0; gen--) {
        const next = _.filter(data, { generation: gen })

        // Add parents to previous sibling groups
        sorted = sorted.map((group) => {
            return [_.remove(next, { id: group[0].parentBranch })[0], ...group]
        })

        // Add childless siblings of those parents to outer layer
        sorted = [...sorted, ...next.map((branch) => [branch])]

        // Group by next parent
        sorted = Object.values(
            _.groupBy(sorted, (group) => group[0].parentBranch),
        )

        // Order by horizontal offset and flatten for next pass
        sorted = sorted.map((group) => {
            return _.flatten(
                _.orderBy(group, (branch) => branch[0].offset, 'desc'),
            )
        })
    }

    return _.flatten(sorted)
}

function positionBranches(data) {
    // Apply horizontal offsets and initialize branch id list for each row
    data.forEach((row) => {
        row.ids = [row.id]
        row.diffs = [...Array(row.offset).fill(null), ...row.diffs]
    })

    // Insert spacers where space should be left for drawn lines
    for (let i = 1; i < data.length; i++) {
        // Each row starting with the second
        const lineX = data[i].offset - 1

        for (let ii = i; data[ii].id != data[i].parentBranch && i > 0; ii--) {
            // This row up until parent
            const diffs = data[ii].diffs

            if (diffs[lineX] == null) {
                diffs[lineX] = { connections: 1, spacer: true }
            } else diffs[lineX].connections++
        }
    }

    // Move branches up to the highest row where there is space
    for (let i = 2; i < data.length; i++) {
        // Each row starting with the third
        // Determine how far upwards this branch can move
        const start = data[i].offset
        const end = data[i].diffs.length - 1
        let newRow = i

        for (
            let ii = i - 1;
            !data[ii].ids.includes(data[i].parentBranch) && ii > 0;
            ii--
        ) {
            // Up until parent
            for (let j = start; j <= end; j++) {
                // Each cell directly above
                if (data[ii].diffs[j] != null) break

                if (j < end) continue

                newRow = ii
            }
        }

        if (newRow == i) continue

        // Move branch
        for (let j = start; j <= end; j++) {
            data[newRow].diffs[j] = data[i].diffs[j]
        }

        data[newRow].ids.push(data[i].id)
        data.splice(i--, 1)

        // Handle spacers that no longer belong to this branch
        for (let ii = i; ii > newRow; ii--) {
            const diffs = data[ii].diffs
            const spacerX = start - 1

            if (diffs[spacerX].connections > 1) diffs[spacerX].connections--
            else diffs[spacerX] = null
        }

        // Extend spacers that belong to child branches
        for (let j = start; j <= end; j++) {
            const nextRowDiffs = data[i + 1]?.diffs

            if (nextRowDiffs?.[j]?.spacer) {
                for (let ii = i; ii > newRow; ii--) {
                    data[ii].diffs[j] = {
                        connections: nextRowDiffs[j].connections,
                        spacer: true,
                    }
                }
            }
        }
    }

    return data
}

function cellAt(row, col) {
    return diffsArray.value[row]?.diffs[col]
}

function edgePath({ from, to, branchStart }) {
    const x2 = to.c * cellStrideX
    const y2 = to.r * cellStrideY + diffSize / 2

    if (!branchStart) {
        // Straight line from parent's right edge to child's left edge
        const x1 = from.c * cellStrideX + diffSize

        return `M ${x1} ${y2} H ${x2}`
    }

    // Curved line from parent's bottom edge to child's left edge
    const x1 = from.c * cellStrideX + diffSize / 2
    const y1 = from.r * cellStrideY + diffSize
    const r = Math.min(30, x2 - x1, y2 - y1)

    return `M ${x1} ${y1} V ${y2 - r} Q ${x1} ${y2} ${x1 + r} ${y2} H ${x2}`
}

function _renameBranch(id, name) {
    const branch = _.find(props.branches, { Id: id })

    if (!branch) return

    branch.Name = name
}

function _updateDiff(id, value) {
    const diff = _.find(props.diffs, { Id: id })

    if (!diff) return

    diff.Message = value.message
}
</script>
