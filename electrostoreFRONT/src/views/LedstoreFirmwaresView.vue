<script setup lang="ts">
import { ref } from "vue";

import { useViewScroll } from "@/composables";
import { useLedstoreFirmwaresStore, useAuthStore } from "@/stores";

import type { FilterLabel } from "@/types/filter";
import type { TableauLabel, TableauMeta } from "@/types/tableau";
import type { RSQLFilter, RSQLSort } from "@/types/rsql"; // NOSONAR

const ledstoreFirmwaresStore = useLedstoreFirmwaresStore();
const authStore = useAuthStore();

const platformOptions = {
	esp32: "ESP32",
	esp8266: "ESP8266",
};

const filter = ref<FilterLabel[]>([
	{ key: "version_ledstore_firmware", value: "", type: "text", label: "ledstoreFirmwares.FilterVersion", compareMethod: "=like=" },
	{ key: "platform_ledstore_firmware", value: undefined, type: "datalist", options: platformOptions, label: "ledstoreFirmwares.FilterPlatform", compareMethod: "==" },
]);
const tableauLabel = ref<TableauLabel[]>([
	{ label: "ledstoreFirmwares.Version", sortable: true, key: "version_ledstore_firmware", valueKey: "version_ledstore_firmware", type: "text" },
	{ label: "ledstoreFirmwares.Platform", sortable: true, key: "platform_ledstore_firmware", valueKey: "platform_ledstore_firmware", type: "enum", options: platformOptions },
	{ label: "ledstoreFirmwares.Size", sortable: true, key: "size_ledstore_firmware", valueKey: "size_ledstore_firmware", type: "number" },
	{ label: "ledstoreFirmwares.Sha256", sortable: false, key: "sha256_ledstore_firmware", valueKey: "sha256_ledstore_firmware", type: "text" },
	{ label: "ledstoreFirmwares.CreatedAt", sortable: true, key: "created_at", valueKey: "created_at", type: "datetime" },
]);
const tableauMeta = ref<TableauMeta>({
	key: "id_ledstore_firmware",
	path: "/ledstore-firmwares/",
	saveState: true,
	stateKey: "ledstoreFirmwaresTableState",
});
const filterReady = ref(false);
useViewScroll(false);
</script>

<template>
	<div>
		<h2 class="text-2xl font-bold mb-4 mr-2">{{ $t('ledstoreFirmwares.Title') }}</h2>
		<p class="text-sm text-gray-600 mb-2">{{ $t('ledstoreFirmwares.Description') }}</p>
	</div>
	<div>
		<div :class="{
				'bg-blue-500 hover:bg-blue-600 cursor-pointer': authStore.hasPermission([2]),
				'bg-gray-400 cursor-not-allowed': !authStore.hasPermission([2])
			}"
			class="text-white px-4 py-2 rounded inline-block mb-2">
			<RouterLink v-if="authStore.hasPermission([2])" :to="'/ledstore-firmwares/new'">
				{{ $t('ledstoreFirmwares.Add') }}
			</RouterLink>
			<span v-else class="pointer-events-none">
				{{ $t('ledstoreFirmwares.Add') }}
			</span>
		</div>
		<FilterContainer :filters="filter" :store-data="ledstoreFirmwaresStore.ledstoreFirmwares" @ready="filterReady = true" :save-state="true" state-key="ledstoreFirmwaresFilterState" />
	</div>
	<Tableau v-if="filterReady" :labels="tableauLabel" :meta="tableauMeta"
		:store-data="[ledstoreFirmwaresStore.ledstoreFirmwares]"
		:filters="filter"
		:total-count="ledstoreFirmwaresStore.ledstoreFirmwaresCount(filter)"
		:fetch-function="(limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => ledstoreFirmwaresStore.getLedstoreFirmwareByInterval(limit, offset, expand, filter, sort, clear)"
		:tableau-css="{ component: 'flex-1 overflow-y-auto'}"
	/>
</template>
