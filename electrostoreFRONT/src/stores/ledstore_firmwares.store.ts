import { defineStore } from "pinia";

import { fetchWrapper, createResource } from "@/helpers";
import { API_URL } from "@/helpers/appConfig";
import { isNewId } from "@/utils";

import type { RSQLFilter } from "@/types/rsql";
import type { Edition, WithFile } from "@/types/resource";
import type { components, paths } from "@/types/api";
type ReadLedstoreFirmwareDto = components["schemas"]["ReadLedstoreFirmwareDto"];
type CreateLedstoreFirmwareDto = WithFile<NonNullable<paths["/api/ledstore/firmware"]["post"]["requestBody"]>["content"]["multipart/form-data"], "firmware">;

const baseUrl = `${API_URL}`;

// A firmware is immutable once uploaded: it can be created, listed, downloaded and deleted, never updated.
const ledstoreFirmwareResource = createResource<{ readExtended: ReadLedstoreFirmwareDto, create: CreateLedstoreFirmwareDto }>({
	compositeKey: ["id_ledstore_firmware"],
	generatedField: "id_ledstore_firmware",
	path: [{ keys: [], url: () => "/ledstore/firmware" }],
	entityPath: [{ keys: ["id_ledstore_firmware"], url: ({ id_ledstore_firmware }) => `/ledstore/firmware/${id_ledstore_firmware}` }],
	stateKey: "ledstoreFirmwares",
	countKey: "ledstoreFirmwaresTotalCount",
	editionKey: "ledstoreFirmwareEdition",
});

export const useLedstoreFirmwaresStore = defineStore("ledstoreFirmwares", {
	state: () => ({
		ledstoreFirmwaresTotalCount: {} as Record<string, number>,
		ledstoreFirmwares: {} as Record<string, ReadLedstoreFirmwareDto>,
		ledstoreFirmwareEdition: {} as Record<string, Edition<{ create: CreateLedstoreFirmwareDto }>>,
	}),
	getters: {
		// number of records of the list read with these filters
		ledstoreFirmwaresCount: (state) => (filters?: RSQLFilter[]) => state.ledstoreFirmwaresTotalCount[ledstoreFirmwareResource.toCountKey({}, filters)] ?? 0,
		// the versions loaded for one board, newest first
		ledstoreFirmwaresByPlatform: (state) => (platform: string | null | undefined) => Object.values(state.ledstoreFirmwares)
			.filter((firmware) => firmware.platform_ledstore_firmware === platform)
			.sort((a, b) => (b.id_ledstore_firmware ?? 0) - (a.id_ledstore_firmware ?? 0)),
	},
	actions: {
		getLedstoreFirmwareByInterval: ledstoreFirmwareResource.single.getByInterval,
		getLedstoreFirmwareById: ledstoreFirmwareResource.single.getById,
		createLedstoreFirmware: ledstoreFirmwareResource.single.create,
		getAvailableNewLedstoreFirmwareId: ledstoreFirmwareResource.single.getAvailableNewId,
		deleteLedstoreFirmware: ledstoreFirmwareResource.single.remove,
		loadToEdition(id: string, preset: string | null = null) {
			if (!isNewId(id) && this.ledstoreFirmwares[id]) {
				this.ledstoreFirmwareEdition[id] = { loading: false };
			} else {
				this.ledstoreFirmwareEdition[id] = {
					loading: false,
					isFormData: true,
					platform_ledstore_firmware: "esp32",
				};
				ledstoreFirmwareResource.single.loadEditionPreset.call(this, id, preset);
			}
		},
		setLoadingEdition(id: string, loading: boolean) {
			if (!this.ledstoreFirmwareEdition[id]) {
				this.ledstoreFirmwareEdition[id] = {};
			}
			this.ledstoreFirmwareEdition[id].loading = loading;
		},
		clearEdition(id: string) {
			delete this.ledstoreFirmwareEdition[id];
		},
		async saveAllChanges(id: string) {
			const { isFormData, ...data } = this.ledstoreFirmwareEdition[id];
			return await this.createLedstoreFirmware(data as CreateLedstoreFirmwareDto, isFormData ?? true);
		},
		async downloadLedstoreFirmware(id: string): Promise<Blob> {
			return await fetchWrapper.image({
				url: `${baseUrl}/ledstore/firmware/${id}/download`,
				useToken: "access",
			});
		},
	},
});
