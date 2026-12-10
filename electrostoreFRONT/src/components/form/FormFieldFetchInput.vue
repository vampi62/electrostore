<template>
	<Field v-model="value" :name="field.key" type="hidden" />
	<div class="relative">
		<input
			:id="inputId"
			ref="inputRef"
			type="text"
			autocomplete="off"
			:value="text"
			class="border border-gray-300 rounded px-2 py-1 w-full focus:outline-none focus:ring focus:ring-blue-300"
			:class="{ 'border-red-500': error }"
			:placeholder="field.placeholder ? $t(field.placeholder) : ''"
			:disabled="disabled"
			@input="onInput"
			@focus="onFocus"
			@blur="close"
			@keydown.enter.prevent="close"
			@keydown.esc="close"
		/>
	</div>

	<Teleport to="body">
		<div
			v-show="isOpen"
			ref="menuRef"
			:style="menuStyle"
			class="fixed z-[9999] bg-white border border-gray-300 rounded shadow-lg max-h-60 overflow-y-auto"
		>
			<div
				v-for="option in options"
				:key="option.id"
				class="px-3 py-2 hover:bg-gray-50 cursor-pointer text-sm"
				@mousedown.prevent="selectOption(option)"
			>
				{{ option.label }}
			</div>
			<div v-if="options.length === 0" class="px-3 py-2 text-sm text-gray-400 italic">
				{{ $t('components.VFormNoResultsSaved') }}
			</div>
		</div>
	</Teleport>
	<FormFieldError :error="error" />
</template>

<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from "vue";
import { Field } from "vee-validate";
import { debounce } from "lodash-es";
import FormFieldError from "@/components/form/FormFieldError.vue";
import { useFloatingPanel } from "@/composables/useFloatingPanel";
import type { FormLabel } from "@/types/form";
import type { RSQLFilter, RSQLSort } from "@/types/rsql";

interface FetchOption {
	id: string | number;
	label: string;
	item: Record<string, unknown>;
}

const props = defineProps<{ field: FormLabel; inputId: string; disabled?: boolean; error?: string; modelValue?: unknown }>();
const emit = defineEmits<{
	"update:modelValue": [value: string | Record<string, unknown> | null];
}>();

const inputRef = ref<HTMLInputElement | null>(null);
const menuRef = ref<HTMLElement | null>(null);
const { isOpen, style: menuStyle, open, close, updatePosition } = useFloatingPanel(inputRef, menuRef);

// id of the element picked in the list, null when the text is a free value
const selectedId = ref<string | number | null>(null);

// the model of the field is always the text (picked or typed)
const text = computed<string>(() => (props.modelValue === null || props.modelValue === undefined ? "" : String(props.modelValue)));

// bound to the hidden vee-validate Field so the text is validated by the schema
const value = computed({
	get: () => props.modelValue,
	set: (newValue: unknown) => emit("update:modelValue", newValue === null ? "" : String(newValue)),
});

const labelKey = computed(() => props.field.fetchStoreKey ?? "");
const valueKey = computed(() => props.field.fetchValueKey || "id");

const options = computed<FetchOption[]>(() => {
	const { fetchStore } = props.field;
	if (!fetchStore) {
		return [];
	}
	const search = text.value.toLowerCase();
	return (Object.values(fetchStore) as Record<string, unknown>[])
		.filter((item) => String(item[labelKey.value]).toLowerCase().includes(search))
		.map((item) => ({
			id: item[valueKey.value] as string | number,
			label: String(item[labelKey.value]),
			item,
		}));
});

async function search() {
	const { fetchFunction } = props.field;
	if (!fetchFunction) {
		return;
	}
	const filter: RSQLFilter[] = [{ key: labelKey.value, compareMethod: "=like=", value: text.value }];
	const sort: RSQLSort = { key: labelKey.value, order: "asc" };
	await fetchFunction(10, 0, [], filter, sort, false);
}

const debouncedSearch = debounce(async() => {
	await search();
	await nextTick();
	updatePosition();
}, 300);

onBeforeUnmount(() => debouncedSearch.cancel());

async function onFocus() {
	await open();
	await search();
}

function onInput(event: Event) {
	const newText = (event.target as HTMLInputElement).value;
	emit("update:modelValue", newText);

	// the text no longer matches the picked element: free value, the view can reset its related fields
	if (selectedId.value !== null) {
		selectedId.value = null;
		emit("update:modelValue", { id: null, text: newText, item: null });
	}

	void open();
	debouncedSearch();
}

function selectOption(option: FetchOption) {
	selectedId.value = option.id;
	emit("update:modelValue", { id: option.id, text: option.label, item: option.item });
	close();
}
</script>
