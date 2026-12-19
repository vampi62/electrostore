<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref, inject } from "vue";
import { useRoute, useRouter } from "vue-router";
import { useI18n } from "vue-i18n";
import * as Yup from "yup";

import { useViewScroll, useTabGuard } from "@/composables";
import type { useNotification } from "@/composables";
import type FormContainer from "@/components/FormContainer.vue";
import type Store from "@/components/Store.vue";
import { isNewId } from "@/utils";
import { StorePositionMode } from "@/enums";
import { useConfigsStore, useLedstoreFirmwaresStore, useStoresStore, useStoresTagsStore, useStoresBoxsStore, useStoresLedsStore, useItemsBoxsStore, useEquipementsBoxsStore, useTagsStore, useItemsStore, useZonesStore, useEquipementsStore, useAuthStore } from "@/stores";

import type { FilterLabel } from "@/types/filter";
import type { FormLabel } from "@/types/form";
import type { TableauLabel, TableauMeta, TableauRowData } from "@/types/tableau";
import type { RSQLFilter, RSQLSort } from "@/types/rsql"; // NOSONAR
import type { components } from "@/types/api";
import type { ShowParams } from "@/types/store"; // NOSONAR

type CreateStoreDto = components["schemas"]["CreateStoreDto"];
type UpdateStoreDto = components["schemas"]["UpdateStoreDto"];
type CreateLedByStoreDto = components["schemas"]["CreateLedByStoreDto"];
type UpdateBulkLedByStoreDto = components["schemas"]["UpdateBulkLedByStoreDto"];
type CreateBoxByStoreDto = components["schemas"]["CreateBoxByStoreDto"];
type UpdateBulkBoxByStoreDto = components["schemas"]["UpdateBulkBoxByStoreDto"];
type CreateItemBoxByBoxDto = components["schemas"]["CreateItemBoxByBoxDto"];

const { addNotification } = inject("useNotification") as ReturnType<typeof useNotification>;
const { t } = useI18n();
const route = useRoute();
const router = useRouter();

const configsStore = useConfigsStore();
const storesStore = useStoresStore();
const ledstoreFirmwaresStore = useLedstoreFirmwaresStore();
const storesTagsStore = useStoresTagsStore();
const storesBoxsStore = useStoresBoxsStore();
const storesLedsStore = useStoresLedsStore();
const itemBoxsStore = useItemsBoxsStore();
const equipementBoxsStore = useEquipementsBoxsStore();
const tagsStore = useTagsStore();
const itemsStore = useItemsStore();
const zonesStore = useZonesStore();
const equipementsStore = useEquipementsStore();
const authStore = useAuthStore();

const storeId = ref(route.params.id as string);
const preset = ref(typeof route.query.preset === "string" ? route.query.preset : null);

const storePositionModeOptions = {
	[StorePositionMode.Grid]: t("store.PositionModeGrid"),
	[StorePositionMode.Border]: t("store.PositionModeBorder"),
};
const zoneSelectOptions = computed(() => {
	const options: Record<number, string> = { 0: t("store.NoZone") };
	for (const zone of Object.values(zonesStore.zones)) {
		if (zone.id_zone !== undefined) {
			options[zone.id_zone] = zone.name_zone ?? "";
		}
	}
	return options;
});

// every new element has its own edition space in the store, so several tabs can create an element at the same time
if (isNewId(storeId.value)) {
	storeId.value = storesStore.getAvailableNewStoreId();
}

const formContainer = ref<InstanceType<typeof FormContainer> | null>(null);

async function fetchAllData() {
	zonesStore.getZoneByInterval(100, 0);
	if (isNewId(storeId.value)) {
		storesStore.loadToEdition(storeId.value, preset.value);
	} else {
		storesStore.setLoadingEdition(storeId.value, true);
		try {
			await storesStore.getStoreById(storeId.value, ["boxs", "leds"]);
		} catch {
			delete storesStore.stores[storeId.value];
			addNotification({ message: t("store.NotFound"), type: "error" });
			router.push("/stores");
			return;
		}
		storesTagsStore.getStoreTagByInterval({ id_store: storeId.value }, 100, 0, ["tag"]);
		storesStore.loadToEdition(storeId.value);
		fetchFirmwares();
	}
}
onMounted(() => {
	fetchAllData();
});

// ledstore firmware: version reported by the store and remote update
const firmwareSelected = ref("");
const firmwareUpdateLoading = ref(false);
const storeFirmwarePlatform = computed(() => storesStore.stores[storeId.value]?.ledstore_platform_store);
const storeFirmwareVersions = computed(() => ledstoreFirmwaresStore.ledstoreFirmwaresByPlatform(storeFirmwarePlatform.value));
const firmwareVersionLabel = computed(() => {
	const store = storesStore.stores[storeId.value];
	if (!store?.ledstore_version_store) {
		return t("store.FirmwareUnknown");
	}
	return store.ledstore_platform_store ? `${store.ledstore_version_store} (${store.ledstore_platform_store})` : store.ledstore_version_store;
});
const firmwarePending = computed(() => {
	const store = storesStore.stores[storeId.value];
	if (!store?.ota_version_store || !store.ota_expires_at_store || new Date(store.ota_expires_at_store).getTime() < Date.now()) {
		return null;
	}
	return { version: store.ota_version_store, expiresAt: new Date(store.ota_expires_at_store).toLocaleTimeString() };
});
const firmwareUpdateDisabledReason = computed(() => {
	const store = storesStore.stores[storeId.value];
	if (!store?.is_mqtt_connected_store) {
		return t("store.FirmwareStoreOffline");
	}
	if (!store.ledstore_platform_store) {
		return t("store.FirmwarePlatformUnknown");
	}
	return "";
});
async function fetchFirmwares() {
	const platform = storeFirmwarePlatform.value;
	if (!platform) {
		return;
	}
	try {
		await ledstoreFirmwaresStore.getLedstoreFirmwareByInterval(100, 0, [], [{ key: "platform_ledstore_firmware", compareMethod: "==", value: platform }], { key: "id_ledstore_firmware", order: "desc" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
}
const firmwareUpdate = async() => {
	if (!firmwareSelected.value) {
		return;
	}
	firmwareUpdateLoading.value = true;
	try {
		await storesStore.updateStoreFirmware(storeId.value, firmwareSelected.value);
		addNotification({ message: t("store.FirmwareUpdateSent", { version: firmwareSelected.value }), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	} finally {
		firmwareUpdateLoading.value = false;
	}
};
onBeforeUnmount(() => {
	storesStore.clearEdition(storeId.value);
});

// store
const storeGrid = ref<InstanceType<typeof Store> | null>(null);
const storeDeleteModalShow = ref(false);
const buildStorePayload = () => {
	const edition = storesStore.storeEdition[storeId.value];
	const payload = { ...edition };
	delete payload.loading;
	if (!payload.id_zone) {
		delete payload.id_zone;
		delete payload.xmin_store;
		delete payload.ymin_store;
		delete payload.xmax_store;
		delete payload.ymax_store;
		if (!isNewId(storeId.value)) {
			payload.unset_zone_store = true;
		}
	}
	return payload;
};
const storeSave = async() => {
	try {
		const validationResults = await Promise.all([
			formContainer.value?.validate(),
		]);
		const allValid = validationResults.every((result) => result && result.valid);
		if (!allValid) {
			const nbErrors = validationResults.reduce((sum, result) => sum + (result ? Object.keys(result.errors).length : 0), 0);
			addNotification({
				message: t("store.FormValidationError", { count: nbErrors }),
				type: "error",
			});
			storesStore.setLoadingEdition(storeId.value, false);
			return;
		}
		if (storeGrid.value && !storeGrid.value.checkOutOfGrid()) {
			storesStore.setLoadingEdition(storeId.value, false);
			return;
		}
		if (isNewId(storeId.value)) {
			const newId = await storesStore.createStoreComplete({
				store: buildStorePayload() as CreateStoreDto,
				leds: Object.values(storesLedsStore.ledEditionByStore(storeId.value)) as CreateLedByStoreDto[],
				boxs: Object.values(storesBoxsStore.boxEditionByStore(storeId.value)) as CreateBoxByStoreDto[],
			});
			storesTagsStore.copyStoreTagByKeyPart("id_store", storeId.value, newId);
			await storesTagsStore.pushStoreTagChange({ id_store: newId });
			storesStore.loadToEdition(newId);
			addNotification({ message: t("store.Created"), type: "success" });
			const tempId = storeId.value;
			storeId.value = String(newId);
			storesStore.clearEdition(tempId);
			router.push("/stores/" + storeId.value);
			// reload the store data
			await storesStore.getStoreById(storeId.value, ["boxs", "leds"]);
			storesStore.loadToEdition(storeId.value);
		} else {
			await storesStore.updateStoreComplete(storeId.value, {
				store: buildStorePayload() as UpdateStoreDto,
				leds: Object.values(storesLedsStore.ledEditionByStore(storeId.value)) as UpdateBulkLedByStoreDto[],
				boxs: Object.values(storesBoxsStore.boxEditionByStore(storeId.value)) as UpdateBulkBoxByStoreDto[],
			});
			await storesTagsStore.pushStoreTagChange({ id_store: storeId.value });
			addNotification({ message: t("store.Updated"), type: "success" });
			await storesStore.getStoreById(storeId.value, ["boxs", "leds"]);
			storesStore.loadToEdition(storeId.value);
		}
	} catch (e) {
		addNotification({ message: e, type: "error" });
	} finally {
		storesStore.storeEdition[storeId.value].loading = false;
	}
};
const storeDelete = async() => {
	try {
		await storesStore.deleteStore(storeId.value);
		addNotification({ message: t("store.Deleted"), type: "success" });
		router.push("/stores");
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
	storeDeleteModalShow.value = false;
};

const createSchema = () => {
	const edition = storesStore.storeEdition[storeId.value];
	const shape: Record<string, Yup.AnySchema> = {};
	if (!edition) {
		return Yup.object().shape(shape);
	}
	shape.name_store = Yup.string()
		.max(configsStore.getConfigNumber("max_length_name"), t("store.NameMaxLength", { count: configsStore.getConfigNumber("max_length_name") }))
		.required(t("store.NameRequired"));
	shape.mqtt_name_store = Yup.string()
		.max(configsStore.getConfigNumber("max_length_name"), t("store.MQTTNameMaxLength", { count: configsStore.getConfigNumber("max_length_name") }))
		.matches(/^[A-Za-z0-9][A-Za-z0-9._-]*$/, t("store.MQTTNameFormat"))
		.required(t("store.MQTTNameRequired"));
	shape.xlength_store = Yup.number()
		.min(1, t("store.XLengthMin"))
		.typeError(t("store.XLengthType"))
		.required(t("store.XLengthRequired"));
	shape.ylength_store = Yup.number()
		.min(1, t("store.YLengthMin"))
		.typeError(t("store.YLengthType"))
		.required(t("store.YLengthRequired"));
	const isZoneSelected = (val: unknown) => !!val;
	shape.xmin_store = Yup.number().nullable().typeError(t("store.ZoneCoordType"))
		.when("id_zone", ([zone], fieldSchema) => isZoneSelected(zone) ? fieldSchema.required(t("store.ZoneCoordRequired")) : fieldSchema);
	shape.ymin_store = Yup.number().nullable().typeError(t("store.ZoneCoordType"))
		.when("id_zone", ([zone], fieldSchema) => isZoneSelected(zone) ? fieldSchema.required(t("store.ZoneCoordRequired")) : fieldSchema);
	shape.xmax_store = Yup.number().nullable().typeError(t("store.ZoneCoordType"))
		.when("id_zone", ([zone], fieldSchema) => isZoneSelected(zone) ? fieldSchema.required(t("store.ZoneCoordRequired")) : fieldSchema)
		.when("xmin_store", ([xmin], fieldSchema) => (xmin === undefined || xmin === null) ? fieldSchema : fieldSchema.moreThan(xmin, t("store.ZoneXMaxGreater")));
	shape.ymax_store = Yup.number().nullable().typeError(t("store.ZoneCoordType"))
		.when("id_zone", ([zone], fieldSchema) => isZoneSelected(zone) ? fieldSchema.required(t("store.ZoneCoordRequired")) : fieldSchema)
		.when("ymin_store", ([ymin], fieldSchema) => (ymin === undefined || ymin === null) ? fieldSchema : fieldSchema.moreThan(ymin, t("store.ZoneYMaxGreater")));
	return Yup.object().shape(shape);
};

const schemaItem = Yup.object().shape({
	quantity_item_box: Yup.number()
		.required(t("store.ItemQuantityRequired"))
		.typeError(t("store.ItemQuantityNumber"))
		.min(0, t("store.ItemQuantityMin")),
	threshold_max_item_item_box: Yup.number()
		.required(t("store.ItemMaxThresholdRequired"))
		.typeError(t("store.ItemMaxThresholdNumber"))
		.min(1, t("store.ItemMaxThresholdMin")),
});

// box & item
const storeBoxEditModalShow = ref(false);
const storeItemAddModalShow = ref(false);
const storeEquipementAddModalShow = ref(false);
const boxId = ref("");
const showBoxContent = async(idBox: string) => {
	boxId.value = idBox;
	try {
		let offset = 0;
		const limit = 100;
		do {
			await itemBoxsStore.getItemBoxByInterval({ id_store: storeId.value, id_box: idBox }, limit, offset, ["item"]);
			offset += limit;
		} while (offset < itemBoxsStore.itemBoxsCountByBox(idBox));
		for (const item of Object.values(itemsStore.items)) {
			if (item.url_thumbnail_item) {
				await itemsStore.showThumbnailById(String(item.id_item));
			}
		}
		offset = 0;
		do {
			await equipementBoxsStore.getEquipementBoxByInterval({ id_store: storeId.value, id_box: idBox }, limit, offset, ["equipement"]);
			offset += limit;
		} while (offset < equipementBoxsStore.equipementBoxsCountByBox(idBox));
		for (const equipement of Object.values(equipementsStore.equipements)) {
			if (equipement.url_thumbnail_equipement) {
				await equipementsStore.showThumbnailById(String(equipement.id_equipement));
			}
		}
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
	storeBoxEditModalShow.value = true;
};
const equipementSave = async(equipement: TableauRowData) => {
	try {
		await equipementBoxsStore.createEquipementBox({ id_store: storeId.value, id_box: boxId.value }, { id_equipement: equipement.id_equipement });
		addNotification({ message: t("store.EquipementAdded"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};
const equipementDelete = async(equipement: TableauRowData) => {
	try {
		await equipementBoxsStore.deleteEquipementBox({ id_equipement: equipement.id_equipement, id_box: boxId.value });
		addNotification({ message: t("store.EquipementDeleted"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};
const filterEquipement = ref<FilterLabel[]>([
	{ key: "reference_name_equipement", value: "", type: "text", label: "", placeholder: t("store.EquipementFilterPlaceholder"), compareMethod: "=like=", class: "w-full" },
]);
const itemSave = async(item: TableauRowData) => {
	if (itemBoxsStore.itemBoxsByBox(boxId.value)[item.id_item]) {
		try {
			schemaItem.validateSync(itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item], { abortEarly: false });
			await itemBoxsStore.updateItemBox({ id_item: item.id_item, id_box: boxId.value }, itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item]);
			addNotification({ message: t("store.ItemUpdated"), type: "success" });
			delete itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item];
		} catch (e) {
			addNotification({ message: e, type: "error" });
			return;
		}
	} else {
		try {
			schemaItem.validateSync(itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item], { abortEarly: false });
			await itemBoxsStore.createItemBox({ id_store: storeId.value, id_box: boxId.value }, itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item] as CreateItemBoxByBoxDto);
			addNotification({ message: t("store.ItemAdded"), type: "success" });
			delete itemBoxsStore.itemBoxEditionByBox(boxId.value)[item.id_item];
		} catch (e) {
			addNotification({ message: e, type: "error" });
			return;
		}
	}
};
const itemDelete = async(item: TableauRowData) => {
	try {
		await itemBoxsStore.deleteItemBox({ id_item: item.id_item, id_box: boxId.value });
		addNotification({ message: t("store.ItemDeleted"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};

const filterItem = ref<FilterLabel[]>([
	{ key: "reference_name_item", value: "", type: "text", label: "", placeholder: t("store.ItemFilterPlaceholder"), compareMethod: "=like=", class: "w-full" },
]);

// tag
const filterTag = ref<FilterLabel[]>([
	{ key: "name_tag", value: "", type: "text", label: "", placeholder: t("store.TagFilterPlaceholder"), compareMethod: "=like=", class: "w-full" },
]);
function tagSave(id_tag: number) {
	try {
		// re-adding a tag that is only pending deletion locally just cancels that pending deletion
		if (storesTagsStore.storeTagReadyByStore(storeId.value)?.[id_tag]?.status === "deleted") {
			delete storesTagsStore.storeTagReadyByStore(storeId.value)[id_tag];
			addNotification({ message: t("store.TagRestored"), type: "success" });
			return;
		}
		storesTagsStore.storeTagEditionByStore(storeId.value)[id_tag] = { id_tag };
		storesTagsStore.valideStoreTagEditionByKey({ id_store: storeId.value, id_tag: String(id_tag) }, "created");
		delete storesTagsStore.storeTagEditionByStore(storeId.value)[id_tag];
		addNotification({ message: t("store.TagAdded"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
}
function tagDelete(id_tag: string) {
	try {
		// a tag that was only staged as a pending creation is simply dropped, nothing to push
		if (storesTagsStore.storeTagReadyByStore(storeId.value)?.[id_tag]?.status === "created") {
			delete storesTagsStore.storeTagReadyByStore(storeId.value)[id_tag];
		} else {
			storesTagsStore.valideStoreTagEditionByKey({ id_store: storeId.value, id_tag: id_tag }, "deleted");
		}
		addNotification({ message: t("store.TagDeleted"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
}
function tagRestore(id_tag: string) {
	try {
		delete storesTagsStore.storeTagReadyByStore(storeId.value)[id_tag];
		addNotification({ message: t("store.TagRestored"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
}

const labelTableauBoxItem = ref<TableauLabel[]>([
	{ label: "store.ItemName", sortable: true, key: "Item.reference_name_item", sourceKey: "id_item", type: "text", 
		storeRessourceId: 1,  valueKey: "reference_name_item" },
	{ label: "store.ItemQuantity", sortable: true, key: "quantity_item_box", valueKey: "quantity_item_box", type: "number" },
	{ label: "store.ItemMaxThreshold", sortable: true, key: "threshold_max_item_item_box", valueKey: "threshold_max_item_item_box", type: "number" },
	{ label: "store.ItemImg", sortable: false, key: "id_item", sourceKey: "id_item", type: "image", fieldUrl: "url_thumbnail_item", 
		storeRessourceId: 2 },
]);
const metaTableauBoxItem = ref<TableauMeta>({
	key: "id_item",
	path: "/inventory/",
	newTab: true,
	expand: ["item"],
});
const labelTableauModalItem = ref<TableauLabel[]>([
	{ label: "store.ItemName", sortable: true, key: "reference_name_item", valueKey: "reference_name_item", type: "text" },
	{ label: "store.ItemImg", sortable: false, key: "id_item", sourceKey: "id_item", type: "image", fieldUrl: "url_thumbnail_item", 
		storeRessourceId: 2 },
	{ label: "store.ItemQuantity", sortable: true, key: "ItemsBoxs.quantity_item_box", sourceKey: "id_item", type: "number", canEdit: true, 
		storeRessourceId: 1, valueKey: "quantity_item_box" },
	{ label: "store.ItemMaxThreshold", sortable: true, key: "ItemsBoxs.threshold_max_item_item_box", sourceKey: "id_item", type: "number", canEdit: true, 
		storeRessourceId: 1, valueKey: "threshold_max_item_item_box" },
	{ label: "store.ItemActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "",
			icon: "fa-solid fa-plus",
			showCondition: "store[1]?.[rowData.id_item] === undefined && !edition?.id_item",
			action: (row: TableauRowData) => {
				itemBoxsStore.itemBoxEditionByBox(boxId.value)[row.id_item] = { quantity_item_box: 0, threshold_max_item_item_box: 1, id_item: row.id_item };
			},
			class: "px-3 py-1 bg-blue-500 text-white rounded-lg hover:bg-blue-600",
		},
		{
			label: "",
			icon: "fa-solid fa-edit",
			showCondition: "store[1]?.[rowData.id_item] && !edition?.id_item",
			action: (row: TableauRowData) => {
				itemBoxsStore.itemBoxEditionByBox(boxId.value)[row.id_item] = { ...itemBoxsStore.itemBoxsByBox(boxId.value)[row.id_item] };
			},
			class: "px-3 py-1 bg-blue-500 text-white rounded-lg hover:bg-blue-600",
		},
		{
			label: "",
			icon: "fa-solid fa-save",
			showCondition: "edition?.id_item",
			action: (row: TableauRowData) => itemSave(row),
			class: "px-3 py-1 bg-green-500 text-white rounded-lg hover:bg-green-600",
			animation: true,
		},
		{
			label: "",
			icon: "fa-solid fa-times",
			showCondition: "edition?.id_item",
			action: (row: TableauRowData) => {
				delete itemBoxsStore.itemBoxEditionByBox(boxId.value)[row.id_item];
			},
			class: "px-3 py-1 bg-gray-400 text-white rounded-lg hover:bg-gray-500",
		},
		{
			label: "",
			icon: "fa-solid fa-trash",
			showCondition: "store[1]?.[rowData.id_item]",
			action: (row: TableauRowData) => itemDelete(row),
			class: "px-3 py-1 bg-red-500 text-white rounded-lg hover:bg-red-600",
			animation: true,
		},
	] },
]);
const labelTableauBoxEquipement = ref<TableauLabel[]>([
	{ label: "store.EquipementName", sortable: false, key: "Equipement.reference_name_equipement", sourceKey: "id_equipement", type: "text",
		storeRessourceId: 1, valueKey: "reference_name_equipement" },
	{ label: "store.EquipementImg", sortable: false, key: "id_item", sourceKey: "id_equipement", type: "image", fieldUrl: "url_thumbnail_equipement",
		storeRessourceId: 2 },
	{ label: "store.EquipementActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "",
			icon: "fa-solid fa-trash",
			action: (row: TableauRowData) => equipementDelete(row),
			class: "px-3 py-1 bg-red-500 text-white rounded-lg hover:bg-red-600",
			animation: true,
		},
	] },
]);
const metaTableauBoxEquipement = ref<TableauMeta>({
	key: "id_equipement",
	path: "/equipements/",
	newTab: true,
	expand: ["equipement"],
});
const labelTableauModalEquipement = ref<TableauLabel[]>([
	{ label: "store.EquipementName", sortable: true, key: "reference_name_equipement", valueKey: "reference_name_equipement", type: "text" },
	{ label: "store.EquipementImg", sortable: false, key: "id_item", sourceKey: "id_equipement", type: "image", fieldUrl: "url_thumbnail_equipement",
		storeRessourceId: 2 },
	{ label: "store.EquipementActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "",
			icon: "fa-solid fa-save",
			showCondition: "!store[1]?.[rowData.id_equipement]",
			action: (row: TableauRowData) => equipementSave(row),
			class: "px-3 py-1 bg-green-500 text-white rounded-lg hover:bg-green-600",
			animation: true,
		},
		{
			label: "",
			icon: "fa-solid fa-trash",
			showCondition: "store[1]?.[rowData.id_equipement]",
			action: (row: TableauRowData) => equipementDelete(row),
			class: "px-3 py-1 bg-red-500 text-white rounded-lg hover:bg-red-600",
			animation: true,
		},
	] },
]);
const labelForm = computed<FormLabel[]>(() => [
	{ key: "name_store", label: "store.Name", type: "text", enableCondition: "func.hasPermission([2])" },
	{ key: "mqtt_name_store", label: "store.MQTTName", type: "text", enableCondition: "func.hasPermission([2])" },
	{ key: "xlength_store", label: "store.XLength", type: "number", enableCondition: "func.hasPermission([2])" },
	{ key: "ylength_store", label: "store.YLength", type: "number", enableCondition: "func.hasPermission([2])" },
	{ key: "position_mode_store", label: "store.PositionMode", type: "select", options: storePositionModeOptions, typeData: "number", enableCondition: "func.hasPermission([2])" },
	{ key: "id_zone", label: "store.Zone", type: "select", options: zoneSelectOptions.value, typeData: "number", enableCondition: "func.hasPermission([2])" },
	{ key: "xmin_store", label: "store.ZoneXMin", type: "number", enableCondition: "func.hasPermission([2])", showCondition: "edition?.id_zone" },
	{ key: "ymin_store", label: "store.ZoneYMin", type: "number", enableCondition: "func.hasPermission([2])", showCondition: "edition?.id_zone" },
	{ key: "xmax_store", label: "store.ZoneXMax", type: "number", enableCondition: "func.hasPermission([2])", showCondition: "edition?.id_zone" },
	{ key: "ymax_store", label: "store.ZoneYMax", type: "number", enableCondition: "func.hasPermission([2])", showCondition: "edition?.id_zone" },
	{ key: "is_mqtt_connected_store", label: "store.MqttConnected", type: "checkbox", enableCondition: "false" },
	{ key: "mqtt_last_seen_store", label: "store.MqttLastSeen", type: "datetime", enableCondition: "false" },
	{ key: "ledstore_version_store", label: "store.FirmwareVersion", type: "computed", value: firmwareVersionLabel.value, showCondition: "!func.isNewStore()" },
]);
const labelTableauModalTag = ref<TableauLabel[]>([
	{ label: "store.TagName", sortable: true, key: "name_tag", valueKey: "name_tag", type: "text" },
	{ label: "store.TagActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "",
			icon: "fa-solid fa-plus",
			showCondition: "!ready?.status && !store[1]?.[rowData.id_tag]",
			action: (row: TableauRowData) => tagSave(row.id_tag),
			class: "px-3 py-1 bg-green-500 text-white rounded-lg hover:bg-green-600",
			animation: true,
		},
		{
			label: "",
			icon: "fa-solid fa-rotate-left",
			showCondition: "ready?.status === 'deleted'",
			action: (row: TableauRowData) => tagRestore(row.id_tag),
			class: "px-3 py-1 bg-green-500 text-white rounded-lg hover:bg-green-600",
			animation: true,
		},
		{
			label: "",
			icon: "fa-solid fa-trash",
			showCondition: "(ready?.status && ready?.status !== 'deleted') || (store[1]?.[rowData.id_tag] && !ready?.status)",
			action: (row: TableauRowData) => tagDelete(row.id_tag),
			class: "px-3 py-1 bg-red-500 text-white rounded-lg hover:bg-red-600",
			animation: true,
		},
	] },
]);
useViewScroll(true);
useTabGuard(storesStore, () => storeId.value, "storeEdition", [
	{ key: "storeTagReady", get: (id) => storesTagsStore.storeTagReadyByStore(id), set: (id, entries) => storesTagsStore.setStoreTagStagedSlice("ready", { id_store: id }, entries) },
	{ key: "ledEdition", get: (id) => storesLedsStore.ledEditionByStore(id), set: (id, entries) => storesLedsStore.setLedStagedSlice("edition", { id_store: id }, entries) },
	{ key: "boxEdition", get: (id) => storesBoxsStore.boxEditionByStore(id), set: (id, entries) => storesBoxsStore.setBoxStagedSlice("edition", { id_store: id }, entries) },
]);
</script>
<template>
	<div class="flex items-center justify-between mb-4">
		<h2 class="text-2xl font-bold mb-4 mr-2">{{ $t('store.Title') }}</h2>
		<TopButtonEditElement
			path="/stores"
			:buttons="[
				{ type: 'create', showCondition: isNewId(storeId) && authStore.hasPermission([2]), loading: storesStore.storeEdition[storeId]?.loading },
				{ type: 'update', showCondition: !isNewId(storeId) && authStore.hasPermission([2]), loading: storesStore.storeEdition[storeId]?.loading },
				{ type: 'delete', showCondition: !isNewId(storeId) && authStore.hasPermission([2]) },
				{ type: 'back' }
			]"
			@button-create="storeSave" @button-update="storeSave" @button-delete="storeDeleteModalShow = true"/>
	</div>
	<div v-if="storesStore.stores[storeId] || isNewId(storeId)" class="w-full">
		<div class="mb-6 flex justify-between flex-wrap w-full space-y-4 sm:space-y-0 sm:space-x-4">
			<FormContainer ref="formContainer" :schema-builder="createSchema" :labels="labelForm" :store-edition="storesStore.storeEdition[storeId] || {}" :store-data="storesStore.stores[storeId]" :store-user="authStore.user"
				:store-function="{ hasPermission: (validPerm: number[]) => authStore.hasPermission(validPerm), isNewStore: () => isNewId(storeId) }"/>
			<Tags :current-tags="storesTagsStore.storeTagsByStore(storeId)" :ready-store="storesTagsStore.storeTagReadyByStore(storeId)" :tags-store="tagsStore.tags" :tags-draft-store="tagsStore.tagsWithDraft" :can-edit="authStore.hasPermission([1, 2])"
				:delete-function="(value: string) => tagDelete(value)"
				:restore-function="(value: string) => tagRestore(value)"
				:filter-modal="filterTag"
				:tableau-modal="{ 'label': labelTableauModalTag, 'meta': { key: 'id_tag', preventClear: true }, 'css': { component: 'flex-1 overflow-y-auto', tr: 'transition duration-150 ease-in-out hover:bg-gray-200 even:bg-gray-10' }
								, 'fetchFunction': (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => tagsStore.getTagByInterval(limit, offset, expand, filter, sort, clear)
								, 'totalCount': tagsStore.tagsCount(filterTag) }"
				:meta ="{ 'keyPoids': 'weight_tag', 'keyName': 'name_tag' }"
				/>
		</div>
		<div v-if="!isNewId(storeId) && authStore.hasPermission([2])" class="mb-6 p-4 bg-gray-100 rounded">
			<h3 class="text-lg font-semibold mb-2">{{ $t('store.FirmwareUpdate') }}</h3>
			<p v-if="firmwareUpdateDisabledReason" class="text-sm text-gray-600 mb-2">{{ firmwareUpdateDisabledReason }}</p>
			<p v-else-if="storeFirmwareVersions.length === 0" class="text-sm text-gray-600 mb-2">
				{{ $t('store.FirmwareNoneAvailable') }}
				<RouterLink to="/ledstore-firmwares" class="underline">{{ $t('store.FirmwareManage') }}</RouterLink>
			</p>
			<div v-else class="flex flex-wrap items-center gap-2">
				<select v-model="firmwareSelected" class="border rounded px-2 py-1">
					<option value="" disabled>{{ $t('store.FirmwareChoose') }}</option>
					<option v-for="firmware in storeFirmwareVersions" :key="firmware.id_ledstore_firmware" :value="firmware.version_ledstore_firmware">
						{{ firmware.version_ledstore_firmware }}
					</option>
				</select>
				<button type="button" @click="firmwareUpdate"
					:disabled="!firmwareSelected || firmwareUpdateLoading"
					class="px-4 py-2 bg-blue-500 text-white rounded hover:bg-blue-600 disabled:opacity-50 disabled:cursor-not-allowed">
					{{ $t('store.FirmwareInstall') }}
				</button>
				<RouterLink to="/ledstore-firmwares" class="text-sm underline">{{ $t('store.FirmwareManage') }}</RouterLink>
			</div>
			<p v-if="firmwarePending" class="text-sm text-gray-600 mt-2">
				{{ $t('store.FirmwarePending', { version: firmwarePending.version, time: firmwarePending.expiresAt }) }}
			</p>
		</div>
		<div class="mb-6 flex justify-between flex-wrap whitespace-pre">
			<div class="flex-1">
				<Store ref="storeGrid"
					:store-data="storesStore.storeEdition[storeId] || {}"
					:led-edition="storesLedsStore.ledEditionByStore(storeId)"
					:box-edition="storesBoxsStore.boxEditionByStore(storeId)"
					:can-edit="authStore.hasPermission([2])"
					:store-func="{ showLedById: (id: string, data: ShowParams) => storesStore.showLedById(storeId, id, data), showBoxById: (id: string, data: ShowParams) => storesStore.showBoxById(storeId, id, data) }"
					@open-box-content="(id: string) => showBoxContent(id)"
				/>
			</div>
			<div :class="storeBoxEditModalShow ? 'flex' : 'hidden'" class="flex-col max-w-1/2 min-h-32 bg-gray-200 px-2 py-2 rounded" id="storeInputTag">
				<div class="flex justify-between items-center border-b pb-3">
					<h2 class="text-xl mb-4">{{ $t('store.BoxContent') }} (Id : {{ boxId }})</h2>
					<button type="button" @click="storeBoxEditModalShow = false"
						class="text-xl text-gray-500 hover:text-gray-700">&times;</button>
				</div>
				<div v-if="boxId != ''">
					<Tableau :labels="labelTableauBoxItem" :meta="metaTableauBoxItem"
						:store-data="[itemBoxsStore.itemBoxsByBox(boxId),itemsStore.itemsWithDraft,itemsStore.thumbnailsURL]"
						:total-count="itemBoxsStore.itemBoxsCountByBox(boxId)"
						:fetch-function="!isNewId(storeId) && boxId != null ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => itemBoxsStore.getItemBoxByInterval({ id_store: storeId, id_box: boxId }, limit, offset, expand, filter, sort, clear) : undefined"
						:tableau-css="{ component: 'max-h-80', tr: 'transition duration-150 ease-in-out cursor-pointer hover:bg-gray-300 even:bg-gray-100' }"
					>
						<template #append-row>
							<tr @click="storeItemAddModalShow = true"
								class="transition duration-150 ease-in-out hover:bg-gray-300 cursor-pointer">
								<td colspan="4" class="text-center">
									{{ $t('store.AddItem') }}
								</td>
							</tr>
						</template>
					</Tableau>
					<Tableau :labels="labelTableauBoxEquipement" :meta="metaTableauBoxEquipement"
						:store-data="[equipementBoxsStore.equipementBoxsByBox(boxId),equipementsStore.equipementsWithDraft, equipementsStore.thumbnailsURL]"
						:total-count="equipementBoxsStore.equipementBoxsCountByBox(boxId)"
						:fetch-function="!isNewId(storeId) && boxId != null ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => equipementBoxsStore.getEquipementBoxByInterval({ id_store: storeId, id_box: boxId }, limit, offset, expand, filter, sort, clear) : undefined"
						:tableau-css="{ component: 'max-h-80', tr: 'transition duration-150 ease-in-out cursor-pointer hover:bg-gray-300 even:bg-gray-100' }"
					>
						<template #append-row>
							<tr @click="storeEquipementAddModalShow = true"
								class="transition duration-150 ease-in-out hover:bg-gray-300 cursor-pointer">
								<td colspan="2" class="text-center">
									{{ $t('store.AddEquipement') }}
								</td>
							</tr>
						</template>
					</Tableau>
				</div>
			</div>
		</div>
	</div>
	<div v-else>
		{{ $t('store.Loading') }}
	</div>

	<ModalDeleteConfirm :show-modal="storeDeleteModalShow" @close-modal="storeDeleteModalShow = false"
		:delete-action="storeDelete" :text-title="'store.DeleteTitle'"
		:text-p="'store.DeleteText'"/>

	<div v-if="storeItemAddModalShow" class="fixed inset-0 bg-gray-800 bg-opacity-50 flex items-center justify-center z-50"
		@click="storeItemAddModalShow = false">
		<div class="flex flex-col bg-white rounded-lg shadow-lg w-3/4 h-3/4 overflow-y-hidden p-6" @click.stop>
			<div class="flex justify-between items-center border-b pb-3">
				<h2 class="text-2xl font-semibold">{{ $t('store.ItemTitle') }}</h2>
				<button type="button" @click="storeItemAddModalShow = false"
					class="text-gray-500 hover:text-gray-700">&times;</button>
			</div>

			<FilterContainer class="my-4 flex gap-4" :filters="filterItem" :store-data="itemsStore.items" />

			<Tableau id="storeItemTable" :labels="labelTableauModalItem" :meta="{ key: 'id_item' }"
				:store-data="[itemsStore.items, itemBoxsStore.itemBoxsByBox(boxId), itemsStore.thumbnailsURL]"
				:store-edition="itemBoxsStore.itemBoxEditionByBox(boxId)"
				:filters="filterItem"
				:fetch-function="!isNewId(storeId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => itemsStore.getItemByInterval(limit, offset, expand, filter, sort, clear) : undefined"
				:schema="schemaItem"
				:total-count="itemsStore.itemsCount(filterItem)"
				:tableau-css="{ component: 'flex-1 overflow-y-auto', tr: 'transition duration-150 ease-in-out hover:bg-gray-200 even:bg-gray-10' }"
			/>
		</div>
	</div>

	<div v-if="storeEquipementAddModalShow" class="fixed inset-0 bg-gray-800 bg-opacity-50 flex items-center justify-center z-50"
		@click="storeEquipementAddModalShow = false">
		<div class="flex flex-col bg-white rounded-lg shadow-lg w-3/4 h-3/4 overflow-y-hidden p-6" @click.stop>
			<div class="flex justify-between items-center border-b pb-3">
				<h2 class="text-2xl font-semibold">{{ $t('store.EquipementTitle') }}</h2>
				<button type="button" @click="storeEquipementAddModalShow = false"
					class="text-gray-500 hover:text-gray-700">&times;</button>
			</div>

			<FilterContainer class="my-4 flex gap-4" :filters="filterEquipement" :store-data="equipementsStore.equipements" />

			<Tableau :labels="labelTableauModalEquipement" :meta="{ key: 'id_equipement' }"
				:store-data="[equipementsStore.equipements, equipementBoxsStore.equipementBoxsByBox(boxId), equipementsStore.thumbnailsURL]"
				:filters="filterEquipement"
				:fetch-function="!isNewId(storeId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => equipementsStore.getEquipementByInterval(limit, offset, expand, filter, sort, clear) : undefined"
				:total-count="equipementsStore.equipementsCount(filterEquipement)"
				:tableau-css="{ component: 'flex-1 overflow-y-auto', tr: 'transition duration-150 ease-in-out hover:bg-gray-200 even:bg-gray-10' }"
			/>
		</div>
	</div>
</template>