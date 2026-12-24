<script setup lang="ts">
import { onMounted, onBeforeUnmount, ref, computed, inject } from "vue";
import { useRoute, useRouter } from "vue-router";
import { useI18n } from "vue-i18n";
import * as Yup from "yup";

import { useViewScroll, useTabGuard } from "@/composables";
import type { useNotification } from "@/composables";
import type FormContainer from "@/components/FormContainer.vue";
import { isNewId } from "@/utils";
import { useLedstoreFirmwaresStore, useAuthStore } from "@/stores";

const { addNotification } = inject("useNotification") as ReturnType<typeof useNotification>;
const { t } = useI18n();
const route = useRoute();
const router = useRouter();

const ledstoreFirmwaresStore = useLedstoreFirmwaresStore();
const authStore = useAuthStore();

const firmwareId = ref(route.params.id as string);
const preset = ref(typeof route.query.preset === "string" ? route.query.preset : null);

const platformOptions = {
	esp32: "ESP32",
	esp8266: "ESP8266",
};

// every new element has its own edition space in the store, so several tabs can create an element at the same time
if (isNewId(firmwareId.value)) {
	firmwareId.value = ledstoreFirmwaresStore.getAvailableNewLedstoreFirmwareId();
}

const formContainer = ref<InstanceType<typeof FormContainer> | null>(null);

async function fetchAllData() {
	if (isNewId(firmwareId.value)) {
		ledstoreFirmwaresStore.loadToEdition(firmwareId.value, preset.value);
	} else {
		ledstoreFirmwaresStore.setLoadingEdition(firmwareId.value, true);
		try {
			await ledstoreFirmwaresStore.getLedstoreFirmwareById(firmwareId.value);
		} catch {
			delete ledstoreFirmwaresStore.ledstoreFirmwares[firmwareId.value];
			addNotification({ message: t("ledstoreFirmware.NotFound"), type: "error" });
			router.push("/ledstore-firmwares");
			return;
		}
		ledstoreFirmwaresStore.loadToEdition(firmwareId.value);
	}
}
onMounted(() => {
	fetchAllData();
});
onBeforeUnmount(() => {
	ledstoreFirmwaresStore.clearEdition(firmwareId.value);
});

const firmwareDeleteModalShow = ref(false);
const firmwareSave = async() => {
	try {
		const validationResults = await Promise.all([
			formContainer.value?.validate(),
		]);
		const allValid = validationResults.every((result) => result && result.valid);
		if (!allValid) {
			const nbErrors = validationResults.reduce((sum, result) => sum + (result ? Object.keys(result.errors).length : 0), 0);
			addNotification({
				message: t("ledstoreFirmware.FormValidationError", { count: nbErrors }),
				type: "error",
			});
			ledstoreFirmwaresStore.setLoadingEdition(firmwareId.value, false);
			return;
		}
		const id = await ledstoreFirmwaresStore.saveAllChanges(firmwareId.value);
		addNotification({ message: t("ledstoreFirmware.Created"), type: "success" });
		const tempId = firmwareId.value;
		firmwareId.value = String(id);
		ledstoreFirmwaresStore.clearEdition(tempId);
		router.push("/ledstore-firmwares/" + firmwareId.value);
	} catch (e) {
		addNotification({ message: e, type: "error" });
	} finally {
		ledstoreFirmwaresStore.setLoadingEdition(firmwareId.value, false);
	}
};
const firmwareDelete = async() => {
	try {
		await ledstoreFirmwaresStore.deleteLedstoreFirmware(firmwareId.value);
		addNotification({ message: t("ledstoreFirmware.Deleted"), type: "success" });
		router.push("/ledstore-firmwares");
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
	firmwareDeleteModalShow.value = false;
};
const firmwareDownload = async() => {
	const firmware = ledstoreFirmwaresStore.ledstoreFirmwares[firmwareId.value];
	if (!firmware) {
		return;
	}
	try {
		const blob = await ledstoreFirmwaresStore.downloadLedstoreFirmware(firmwareId.value);
		// A gzipped esp8266 image keeps its extension: it cannot be flashed by USB like a plain .bin.
		const isGzip = new Uint8Array(await blob.slice(0, 1).arrayBuffer())[0] === 0x1f;
		const url = URL.createObjectURL(blob);
		const link = document.createElement("a");
		link.href = url;
		link.setAttribute("download", `ledstore-${firmware.platform_ledstore_firmware}-${firmware.version_ledstore_firmware}.bin${isGzip ? ".gz" : ""}`);
		document.body.appendChild(link);
		link.click();
		link.remove();
		URL.revokeObjectURL(url);
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};

// firmware file
const fileInputRef = ref<HTMLInputElement | null>(null);
const triggerFileInput = () => {
	if (ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId.value]?.loading) {
		return;
	}
	fileInputRef.value?.click();
};
const onFirmwareFileChange = (event: Event) => {
	const input = event.target as HTMLInputElement;
	const file = input.files?.[0];
	input.value = "";
	if (!file) {
		return;
	}
	ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId.value].firmware = file;
};
const selectedFileName = computed(() => (ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId.value]?.firmware as File | undefined)?.name ?? "");

const createSchema = () => {
	const edition = ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId.value];
	const shape: Record<string, Yup.AnySchema> = {};
	if (!edition || !isNewId(firmwareId.value)) {
		return Yup.object().shape(shape);
	}
	shape.version_ledstore_firmware = Yup.string()
		.max(32, t("ledstoreFirmware.VersionMaxLength", { count: 32 }))
		.matches(/^[A-Za-z0-9][A-Za-z0-9._-]*$/, t("ledstoreFirmware.VersionInvalid"))
		.required(t("ledstoreFirmware.VersionRequired"));
	shape.platform_ledstore_firmware = Yup.string()
		.oneOf(Object.keys(platformOptions), t("ledstoreFirmware.PlatformRequired"))
		.required(t("ledstoreFirmware.PlatformRequired"));
	shape.sha256_ledstore_firmware = Yup.string()
		.nullable()
		.optional()
		.test("is-sha256", t("ledstoreFirmware.Sha256Invalid"), (value) => !value || /^[A-Fa-f0-9]{64}$/.test(value));
	shape.firmware = Yup.mixed()
		.test("required", t("ledstoreFirmware.FileRequired"), (value) => !!value)
		.test("extension", t("ledstoreFirmware.FileExtension"), (value) => !value || /\.bin(\.gz)?$/i.test((value as File).name));
	return Yup.object().shape(shape);
};

const firmware = computed(() => ledstoreFirmwaresStore.ledstoreFirmwares[firmwareId.value]);
const firmwareVersion = computed(() => firmware.value?.version_ledstore_firmware ?? "");
const firmwarePlatform = computed(() => platformOptions[firmware.value?.platform_ledstore_firmware as keyof typeof platformOptions] ?? firmware.value?.platform_ledstore_firmware ?? "");
const firmwareSha256 = computed(() => firmware.value?.sha256_ledstore_firmware ?? "");
const firmwareSize = computed(() => firmware.value ? `${firmware.value.size_ledstore_firmware} ${t("ledstoreFirmware.Bytes")}` : "");
const firmwareCreatedAt = computed(() => firmware.value?.created_at ? new Date(firmware.value.created_at).toLocaleString() : "");

// a firmware cannot be modified: the form is an upload form when new, a read-only sheet afterwards
const labelForm = computed(() => isNewId(firmwareId.value)
	? [
		{ key: "version_ledstore_firmware", label: "ledstoreFirmware.Version", type: "text", placeholder: "ledstoreFirmware.VersionPlaceholder", enableCondition: "func.hasPermission([2])" },
		{ key: "platform_ledstore_firmware", label: "ledstoreFirmware.Platform", type: "select", options: platformOptions, enableCondition: "func.hasPermission([2])" },
		{ key: "sha256_ledstore_firmware", label: "ledstoreFirmware.ExpectedSha256", type: "text", enableCondition: "func.hasPermission([2])" },
		{ key: "firmware", label: "ledstoreFirmware.File", type: "custom" },
	]
	: [
		{ key: "version_ledstore_firmware", label: "ledstoreFirmware.Version", type: "computed", value: firmwareVersion },
		{ key: "platform_ledstore_firmware", label: "ledstoreFirmware.Platform", type: "computed", value: firmwarePlatform },
		{ key: "sha256_ledstore_firmware", label: "ledstoreFirmware.Sha256", type: "computed", value: firmwareSha256 },
		{ key: "size_ledstore_firmware", label: "ledstoreFirmware.Size", type: "computed", value: firmwareSize },
		{ key: "created_at", label: "ledstoreFirmware.CreatedAt", type: "computed", value: firmwareCreatedAt },
	]);
useViewScroll(true);
useTabGuard(ledstoreFirmwaresStore, () => firmwareId.value, "ledstoreFirmwareEdition");
</script>

<template>
	<div class="flex items-center justify-between mb-4">
		<h2 class="text-2xl font-bold mb-4 mr-2">{{ $t('ledstoreFirmware.Title') }}</h2>
		<TopButtonEditElement
			path="/ledstore-firmwares"
			:buttons="[
				{ type: 'create', showCondition: isNewId(firmwareId) && authStore.hasPermission([2]), loading: ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId]?.loading },
				{ type: 'delete', showCondition: !isNewId(firmwareId) && authStore.hasPermission([2]) },
				{ type: 'back' }
			]"
			@button-create="firmwareSave" @button-delete="firmwareDeleteModalShow = true"/>
	</div>
	<div v-if="firmware || isNewId(firmwareId)" class="w-full">
		<FormContainer ref="formContainer" :schema-builder="createSchema" :labels="labelForm" :store-edition="ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId]" :store-data="firmware" :store-user="authStore.user"
			:store-function="{ hasPermission: (validPerm: number[]) => authStore.hasPermission(validPerm) }">
			<template #firmware>
				<div class="flex items-center gap-2">
					<button type="button" @click="triggerFileInput"
						:disabled="ledstoreFirmwaresStore.ledstoreFirmwareEdition[firmwareId]?.loading"
						class="px-4 py-2 bg-blue-500 text-white rounded hover:bg-blue-600 disabled:opacity-50">
						{{ $t('ledstoreFirmware.ChooseFile') }}
					</button>
					<span class="text-sm text-gray-600">{{ selectedFileName || $t('ledstoreFirmware.NoFile') }}</span>
					<input ref="fileInputRef" type="file" accept=".bin,.gz,application/octet-stream" class="hidden" @change="onFirmwareFileChange" />
				</div>
			</template>
		</FormContainer>
		<div v-if="!isNewId(firmwareId)" class="flex space-x-2 mt-4">
			<button type="button" @click="firmwareDownload"
				class="px-4 py-2 bg-blue-500 text-white rounded hover:bg-blue-600">
				{{ $t('ledstoreFirmware.Download') }}
			</button>
		</div>
	</div>
	<div v-else>
		<div>{{ $t('ledstoreFirmware.Loading') }}</div>
	</div>

	<ModalDeleteConfirm :show-modal="firmwareDeleteModalShow" @close-modal="firmwareDeleteModalShow = false"
		:delete-action="firmwareDelete" :text-title="'ledstoreFirmware.DeleteTitle'"
		:text-p="'ledstoreFirmware.DeleteText'"/>
</template>
