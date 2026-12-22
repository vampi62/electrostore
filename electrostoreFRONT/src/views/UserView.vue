<script setup lang="ts">
import { onMounted, onBeforeUnmount, ref, inject } from "vue";
import { useRoute, useRouter } from "vue-router";
import { useI18n } from "vue-i18n";
import * as Yup from "yup";

import { useViewScroll, useTabGuard } from "@/composables";
import type { useNotification } from "@/composables";
import type FormContainer from "@/components/FormContainer.vue";
import { isNewId, loadLedPreferences, saveLedPreferences, LED_ANIMATIONS, PASSWORD_PATTERN, PASSWORD_MAX_BYTES, isPasswordSizeValid } from "@/utils";
import { UserRole } from "@/enums";
import { VAPID_PUBLIC_KEY } from "@/helpers/appConfig";
import { useConfigsStore, useUsersStore, useCommandsCommentsStore, useProjectsCommentsStore, useEquipementsCommentsStore, useUsersSessionsStore, useUsersPushStore, useCommandsStore, useProjectsStore, useEquipementsStore, useAuthStore } from "@/stores";

import type { FilterLabel } from "@/types/filter";
import type { FormLabel } from "@/types/form";
import type { TableauLabel, TableauRowData } from "@/types/tableau";
import type { RSQLFilter, RSQLSort } from "@/types/rsql"; // NOSONAR
import type { components } from "@/types/api";

type CreateUserDto = components["schemas"]["CreateUserDto"];

const { addNotification } = inject("useNotification") as ReturnType<typeof useNotification>;
const { t } = useI18n();
const route = useRoute();
const router = useRouter();

const configsStore = useConfigsStore();
const usersStore = useUsersStore();
const commandCommentsStore = useCommandsCommentsStore();
const projectCommentsStore = useProjectsCommentsStore();
const equipementCommentsStore = useEquipementsCommentsStore();
const userSessionsStore = useUsersSessionsStore();
const userPushStore = useUsersPushStore();
const commandsStore = useCommandsStore();
const projectsStore = useProjectsStore();
const equipementsStore = useEquipementsStore();
const authStore = useAuthStore();

const userId = ref(route.params.id as string || authStore.user?.id_user);
const preset = ref(typeof route.query.preset === "string" ? route.query.preset : null);

// every new element has its own edition space in the store, so several tabs can create an element at the same time
if (isNewId(userId.value)) {
	userId.value = usersStore.getAvailableNewUserId();
}

const formContainer = ref<InstanceType<typeof FormContainer> | null>(null);

if ((!authStore.hasPermission([1, 2])) && authStore.user?.id_user !== Number(userId.value)) {
	addNotification({ message: t("user.noAccess"), type: "error" });
	if (router.options.history.state?.back) {
		router.back();
	} else {
		router.push("/");
	}
}

async function fetchAllData() {
	if (isNewId(userId.value)) {
		usersStore.loadToEdition(userId.value, preset.value);
	} else {
		usersStore.setLoadingEdition(userId.value, true);
		try {
			await usersStore.getUserById(userId.value);
		} catch {
			delete usersStore.users[userId.value];
			addNotification({ message: t("user.NotFound"), type: "error" });
			if (router.options.history.state?.back) {
				router.back();
			} else {
				router.push("/");
			}
			return;
		}
		usersStore.loadToEdition(userId.value);
	}
}
onBeforeUnmount(() => {
	usersStore.clearEdition(userId.value);
});

const userDeleteModalShow = ref(false);
const userTypeRole = { [UserRole.User]: t("user.FilterRole0"), [UserRole.Moderator]: t("user.FilterRole1"), [UserRole.Admin]: t("user.FilterRole2") };
const userSave = async() => {
	try {
		usersStore.setLoadingEdition(userId.value, true);
		const validationResults = await Promise.all([
			formContainer.value?.validate(),
		]);
		const allValid = validationResults.every((result) => result && result.valid);
		if (!allValid) {
			console.log("Form validation failed");
			console.log(validationResults);
			const nbErrors = validationResults.reduce((sum, result) => sum + (result ? Object.keys(result.errors).length : 0), 0);
			addNotification({
				message: t("user.FormValidationError", { count: nbErrors }),
				type: "error",
			});
			usersStore.setLoadingEdition(userId.value, false);
			return;
		}
		if (isNewId(userId.value)) {
			const data = { ...usersStore.userEdition[userId.value] };
			delete data.is_verified;
			if (authStore.user?.isSSOUser) {
				delete data.current_password_user;
			}
			const newId = await usersStore.createUser(data as CreateUserDto);
			usersStore.loadToEdition(newId);
			addNotification({ message: t("user.Created"), type: "success" });
			const tempId = userId.value;
			userId.value = String(newId);
			usersStore.clearEdition(tempId);
			router.push("/users/" + userId.value);
		} else {
			const data = { ...usersStore.userEdition[userId.value] };
			delete data.is_verified;
			if (!data.password_user) {
				delete data.password_user;
				delete data.confirm_password_user;
			}
			if (authStore.user?.isSSOUser) {
				delete data.current_password_user;
			}
			await usersStore.updateUser(userId.value, data);
			usersStore.loadToEdition(userId.value);
			addNotification({ message: t("user.Updated"), type: "success" });
		}
		usersStore.userEdition[userId.value].password_user = "";
		usersStore.userEdition[userId.value].confirm_password_user = "";
		usersStore.userEdition[userId.value].current_password_user = "";
	} catch (e) {
		addNotification({ message: e, type: "error" });
	} finally {
		usersStore.setLoadingEdition(userId.value, false);
	}
};
const userDelete = async() => {
	try {
		await usersStore.deleteUser(userId.value);
		addNotification({ message: t("user.Deleted"), type: "success" });
		router.push("/users");
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
	userDeleteModalShow.value = false;
};

const revokeToken = async(tokenId: string) => {
	try {
		await userSessionsStore.updateUserSession({ id_user: userId.value, session_id: tokenId }, { "revoked_reason": "Revoked by user" });
		userSessionsStore.getUserSessionById({ id_user: userId.value, session_id: tokenId });
		addNotification({ message: t("user.TokenRevoked"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};

const createSchema = () => {
	const edition = usersStore.userEdition[userId.value];
	const shape: Record<string, Yup.AnySchema> = {};
	if (!edition) {
		return Yup.object().shape(shape);
	}
	shape.name_user = Yup.string()
		.max(configsStore.getConfigNumber("max_length_name"), t("user.NameMaxLength", { count: configsStore.getConfigNumber("max_length_name") }))
		.required(t("user.NameRequired"));
	shape.firstname_user = Yup.string()
		.max(configsStore.getConfigNumber("max_length_name"), t("user.FirstNameMaxLength", { count: configsStore.getConfigNumber("max_length_name") }))
		.required(t("user.FirstNameRequired"));
	shape.email_user = Yup.string()
		.max(configsStore.getConfigNumber("max_length_email"), t("user.EmailMaxLength", { count: configsStore.getConfigNumber("max_length_email") }))
		.required(t("user.EmailRequired"))
		.email(t("user.EmailInvalid"));
	if (edition?.unset_check) {
		shape.password_user = Yup.string()
			.required(t("user.PasswordRequired")).notOneOf([Yup.ref("current_password_user"), null], t("user.PasswordMatch")).matches(
				PASSWORD_PATTERN,
				t("user.PasswordComplexity"),
			)
			.test("password-size", t("user.PasswordTooLong", { count: PASSWORD_MAX_BYTES }), isPasswordSizeValid);
		shape.confirm_password_user = Yup.string()
			.required(t("user.ConfirmPasswordRequired")).oneOf([Yup.ref("password_user")], t("user.ConfirmPasswordMatch")).matches(
				PASSWORD_PATTERN,
				t("user.PasswordComplexity"),
			);
	} else {
		shape.password_user = Yup.string().nullable();
		shape.confirm_password_user = Yup.string().nullable();
	}
	if (authStore.user?.isSSOUser === false) {
		shape.current_password_user = Yup.string()
			.required(t("user.CurrentPasswordRequired"));
	}
	return Yup.object().shape(shape);
};

const labelForm = ref<FormLabel[]>([
	{ key: "name_user", label: "user.Name", type: "text", enableCondition: "edition?.id_user === session?.id_user || func.hasPermission([2])" },
	{ key: "firstname_user", label: "user.FirstName", type: "text", enableCondition: "edition?.id_user === session?.id_user || func.hasPermission([2])" },
	{ key: "email_user", label: "user.Email", type: "text", enableCondition: "edition?.id_user === session?.id_user || func.hasPermission([2])" },
	{ key: "role_user", label: "user.Role", type: "select", options: userTypeRole, enableCondition: "func.hasPermission([2])" },
	{ key: "is_active", label: "user.IsActive", type: "checkbox", enableCondition: "func.hasPermission([2])" },
	{ key: "is_verified", label: "user.IsVerified", type: "checkbox", enableCondition: "false", showCondition: "edition?.is_verified !== undefined" },
	{ key: "unset_check", label: "user.Check", type: "checkbox", enableCondition: "edition?.id_user === session?.id_user || func.hasPermission([2])",
		showCondition: "!session?.isSSOUser && (edition?.id_user === session?.id_user || func.hasPermission([2]))" },
	{ key: "password_user", label: "user.Password", type: "password", enableCondition: "(edition?.id_user === session?.id_user || func.hasPermission([2])) && edition?.unset_check",
		showCondition: "!session?.isSSOUser && (edition?.id_user === session?.id_user || func.hasPermission([2]))" },
	{ key: "confirm_password_user", label: "user.ConfirmPassword", type: "password", enableCondition: "(edition?.id_user === session?.id_user || func.hasPermission([2])) && edition?.unset_check",
		showCondition: "!session?.isSSOUser && (edition?.id_user === session?.id_user || func.hasPermission([2]))" },
	{ key: "current_password_user", label: "user.CurrentPassword", type: "password", enableCondition: "edition?.id_user === session?.id_user || func.hasPermission([2])",
		showCondition: "!session?.isSSOUser && (edition?.id_user === session?.id_user || func.hasPermission([2]))" },
]);

const filterSession = ref<FilterLabel[]>([
	{ key: "is_revoked", disableLocalFilter: true, value: "", typeData: "bool", valueIfTrue: "true", valueIfFalse: "",
		type: "checkbox", label: "user.ShowExpiredAndRevokedTokens", compareMethod: "==" },
]);
const labelTableauSession = ref<TableauLabel[]>([
	{ label: "user.TokenCreatedDate", sortable: true, key: "first_created_at", valueKey: "first_created_at", type: "datetime" },
	{ label: "user.TokenLastLoginDate", sortable: true, key: "created_at", valueKey: "created_at", type: "datetime" },
	{ label: "user.TokenCreatedIP", sortable: true, key: "created_by_ip", valueKey: "created_by_ip", type: "text" },
	{ label: "user.TokenExpireDate", sortable: true, key: "expires_at", valueKey: "expires_at", type: "datetime" },
	{ label: "user.TokenIsValid", sortable: true, key: "is_revoked", valueKey: "is_revoked", type: "bool", condition: "!rowData?.is_revoked" },
	{ label: "user.TokenAuthMethod", sortable: true, key: "auth_method", valueKey: "auth_method", type: "text" },
	{ label: "user.TokenRevokedDate", sortable: true, key: "revoked_at", valueKey: "revoked_at", type: "datetime" },
	{ label: "user.TokenRevokedIP", sortable: true, key: "revoked_by_ip", valueKey: "revoked_by_ip", type: "text" },
	{ label: "user.TokenRevokedReason", sortable: true, key: "revoked_reason", valueKey: "revoked_reason", type: "text" },
	{ label: "user.TokenActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "user.TokenRevoke",
			icon: "fa-solid fa-ban",
			showCondition: "!rowData?.is_revoked",
			action: (row: TableauRowData) => revokeToken(row.session_id),
			class: "bg-red-500 text-white px-2 py-1 rounded hover:bg-red-600",
			animation: true,
		},
	] },
]);
useViewScroll(true);
useTabGuard(usersStore, () => userId.value, "userEdition");

// --- LED preferences (stored in the browser, only editable on the own profile) ---
const ledPreferences = ref(loadLedPreferences(authStore.user?.id_user));
const isOwnProfile = () => authStore.user?.id_user === Number(userId.value);
const ledPreferencesSave = () => {
	try {
		saveLedPreferences(authStore.user?.id_user, ledPreferences.value);
		addNotification({ message: t("user.LedPreferencesSaved"), type: "success" });
	} catch (e) {
		addNotification({ message: e, type: "error" });
	}
};

// --- Push Notifications ---
const pushSupported = typeof globalThis !== "undefined" && "PushManager" in globalThis && "serviceWorker" in navigator && typeof Notification !== "undefined";
const pushSubscriptionId = ref<number | null>(null); // id de l'abonnement actuel dans l'API
const pushLoading = ref(false);
const pushDeviceName = ref("");
const notificationPermission = ref(typeof Notification === "undefined" ? "default" : Notification.permission);

function urlBase64ToUint8Array(base64String: string) {
	const padding = "=".repeat((4 - (base64String.length % 4)) % 4);
	const base64 = (base64String + padding).replaceAll("-","+").replaceAll("_", "/");
	const rawData = globalThis.atob(base64);
	const outputArray = new Uint8Array(rawData.length);
	for (let i = 0; i < rawData.length; ++i) {
		outputArray[i] = rawData.codePointAt(i) || 0;
	}
	return outputArray;
}

async function checkExistingSubscription() {
	if (!pushSupported || isNewId(userId.value)) {
		pushSubscriptionId.value = null;
		return;
	}
	notificationPermission.value = Notification.permission;
	if (Notification.permission !== "granted") {
		pushSubscriptionId.value = null;
		return;
	}
	try {
		const reg = await navigator.serviceWorker.ready;
		const sub = await reg.pushManager.getSubscription();
		if (!sub) {
			pushSubscriptionId.value = null;
			return;
		}
		// Cherche si cet endpoint est déjà enregistré côté API pour cet utilisateur
		await userPushStore.getUserPushSubscriptionByInterval({ id_user: userId.value }, 100, 0, [], [], {}, true);
		const subs = userPushStore.userPushSubscriptionsByUser(userId.value);
		const match = Object.values(subs).find((s) => s.endpoint === sub.endpoint);
		pushSubscriptionId.value = match?.id_user_push_subscription ?? null;
	} catch {
		pushSubscriptionId.value = null;
	}
}

async function subscribePush() {
	if (!pushSupported) {
		addNotification({ message: t("user.PushNotSupported"), type: "error" });
		return;
	}
	pushLoading.value = true;
	try {
		const permission = await Notification.requestPermission();
		notificationPermission.value = permission;
		if (permission !== "granted") {
			addNotification({ message: t("user.PushPermissionDenied"), type: "error" });
			return;
		}
		const vapidKey = VAPID_PUBLIC_KEY;
		if (!vapidKey) {
			addNotification({ message: t("user.PushSubscribeError"), type: "error" });
			return;
		}
		const reg = await navigator.serviceWorker.ready;
		const sub = await reg.pushManager.subscribe({
			userVisibleOnly: true,
			applicationServerKey: urlBase64ToUint8Array(vapidKey),
		});
		const json = sub.toJSON();
		if (!json.endpoint || !json.keys || !json.keys.p256dh || !json.keys.auth) {
			addNotification({ message: t("user.PushSubscribeError"), type: "error" });
			return;
		}
		const created = await userPushStore.createUserPushSubscription({ id_user: userId.value }, {
			endpoint: json.endpoint,
			p256dh: json.keys.p256dh,
			auth: json.keys.auth,
			device_name: pushDeviceName.value || undefined,
		});
		pushSubscriptionId.value = Number(created.split(":").at(-1));
		addNotification({ message: t("user.PushSubscribed"), type: "success" });
	} catch (e) {
		addNotification({ message: t("user.PushSubscribeError"), type: "error" });
		addNotification({ message: e, type: "error" });
	} finally {
		pushLoading.value = false;
	}
}

async function unsubscribePush() {
	if (!pushSupported || !pushSubscriptionId.value) {
		addNotification({ message: t("user.PushNotSupported"), type: "error" });
		return;
	}
	pushLoading.value = true;
	try {
		const reg = await navigator.serviceWorker.ready;
		const sub = await reg.pushManager.getSubscription();
		if (sub) {
			await sub.unsubscribe();
		}
		await userPushStore.deleteUserPushSubscription({ id_user: userId.value, id_user_push_subscription: String(pushSubscriptionId.value) });
		pushSubscriptionId.value = null;
	} catch (e) {
		addNotification({ message: t("user.PushDeleteError"), type: "error" });
		addNotification({ message: e, type: "error" });
	} finally {
		pushLoading.value = false;
	}
}

const sendTestNotification = async() => {
	try {
		await usersStore.sendTestPushNotification(userId.value);
		addNotification({ message: t("user.PushTestSent"), type: "success" });
	} catch (e) {
		addNotification({ message: t("user.PushTestError"), type: "error" });
		addNotification({ message: e, type: "error" });
	}
};
const sendTestEmailNotification = async() => {
	try {
		await usersStore.sendTestEmailNotification(userId.value);
		addNotification({ message: t("user.PushTestSent"), type: "success" });
	} catch (e) {
		addNotification({ message: t("user.PushTestError"), type: "error" });
		addNotification({ message: e, type: "error" });
	}
};

const deletePushSubscriptionFromTable = async(subscriptionId: number) => {
	try {
		if (subscriptionId === pushSubscriptionId.value) {
			if (pushSupported) {
				const reg = await navigator.serviceWorker.ready;
				const sub = await reg.pushManager.getSubscription();
				if (sub) {
					await sub.unsubscribe();
				}
			}
			pushSubscriptionId.value = null;
		}
		await userPushStore.deleteUserPushSubscription({ id_user: userId.value, id_user_push_subscription: String(subscriptionId) });
		addNotification({ message: t("user.PushDeleted"), type: "success" });
	} catch (e) {
		addNotification({ message: t("user.PushDeleteError"), type: "error" });
		addNotification({ message: e, type: "error" });
	}
};

const labelTableauPushSubscriptions = ref<TableauLabel[]>([
	{ label: "user.PushDeviceName", sortable: false, key: "device_name", valueKey: "device_name", type: "text" },
	{ label: "user.PushEndpoint", sortable: false, key: "endpoint", valueKey: "endpoint", type: "text" },
	{ label: "user.PushCreatedAt", sortable: false, key: "created_at", valueKey: "created_at", type: "datetime" },
	{ label: "user.TokenActions", sortable: false, key: "", type: "buttons", buttons: [
		{
			label: "user.PushDeleteBtn",
			icon: "fa-solid fa-trash",
			action: (row: TableauRowData) => deletePushSubscriptionFromTable(row.id_user_push_subscription),
			class: "bg-red-500 text-white px-2 py-1 rounded hover:bg-red-600",
			animation: true,
		},
	] },
]);

onMounted(async() => {
	await fetchAllData().then(() => checkExistingSubscription());
});
</script>

<template>
	<div class="flex items-center justify-between mb-4">
		<h2 class="text-2xl font-bold mb-4 mr-2">{{ $t('user.Title') }}</h2>
		<TopButtonEditElement
			path="/users"
			:buttons="[
				{ type: 'create', showCondition: isNewId(userId) && authStore.hasPermission([1, 2]), loading: usersStore.userEdition[userId]?.loading },
				{ type: 'update', showCondition: !isNewId(userId) && authStore.hasPermission([1, 2]), loading: usersStore.userEdition[userId]?.loading },
				{ type: 'delete', showCondition: !isNewId(userId) && authStore.hasPermission([1, 2]) },
				{ type: 'back' }
			]"
			@button-create="userSave" @button-update="userSave" @button-delete="userDeleteModalShow = true"/>
	</div>
	<div v-if="usersStore.users[userId] || isNewId(userId)" class="w-full">
		<div class="mb-6 flex justify-between flex-wrap w-full space-y-4 sm:space-y-0 sm:space-x-4">
			<FormContainer ref="formContainer" :schema-builder="createSchema" :labels="labelForm" :store-edition="usersStore.userEdition[userId]" :store-data="usersStore.users[userId]" :store-user="authStore.user"
				:store-function="{ hasPermission: (validPerm: number[]) => authStore.hasPermission(validPerm) }"/>
		</div>
		<CollapsibleSection title="user.Participation" :permission="!isNewId(userId)">
			<template #append-row>
				<CollapsibleSection title="user.CommandsComments" :disable-margin="true"
					:total-count="commandCommentsStore.commandCommentsCountByUser(userId)" :permission="!isNewId(userId)">
					<template #append-row>
						<Comment :meta="{ link: '/commands/', idRessource: 'id_command', contenu: 'content_command_comment', key: 'id_command_comment', canEdit: false, roleRequired: false, expand: ['command'] }"
							:store-data="[commandCommentsStore.commandCommentsByUser(userId), usersStore.users]"
							:store-user="authStore.user" :store-config="configsStore"
							:total-count="commandCommentsStore.commandCommentsCountByUser(userId)"
							:fetch-function="!isNewId(userId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => commandCommentsStore.getCommandCommentByInterval({ id_user: userId }, limit, offset, expand, filter, sort, clear) : undefined"
						/>
					</template>
				</CollapsibleSection>
				<CollapsibleSection title="user.ProjectsComments" :disable-margin="true"
					:total-count="projectCommentsStore.projectCommentsCountByUser(userId)" :permission="!isNewId(userId)">
					<template #append-row>
						<Comment :meta="{ link: '/projects/', idRessource: 'id_project', contenu: 'content_project_comment', key: 'id_project_comment', canEdit: false, roleRequired: false, expand: ['project'] }"
							:store-data="[projectCommentsStore.projectCommentsByUser(userId), usersStore.users]"
							:store-user="authStore.user" :store-config="configsStore"
							:total-count="projectCommentsStore.projectCommentsCountByUser(userId)"
							:fetch-function="!isNewId(userId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => projectCommentsStore.getProjectCommentByInterval({ id_user: userId }, limit, offset, expand, filter, sort, clear) : undefined"
						/>
					</template>
				</CollapsibleSection>
				<CollapsibleSection title="user.EquipementsComments" :disable-margin="true"
					:total-count="equipementCommentsStore.equipementCommentsCountByUser(userId)" :permission="!isNewId(userId)">
					<template #append-row>
						<Comment :meta="{ link: '/equipements/', idRessource: 'id_equipement', contenu: 'content_equipement_comment', key: 'id_equipement_comment', canEdit: false, roleRequired: false, expand: ['equipement'] }"
							:store-data="[equipementCommentsStore.equipementCommentsByUser(userId), equipementsStore.equipementsWithDraft]"
							:store-user="authStore.user" :store-config="configsStore"
							:total-count="equipementCommentsStore.equipementCommentsCountByUser(userId)"
							:fetch-function="!isNewId(userId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => equipementCommentsStore.getEquipementCommentByInterval({ id_user: userId }, limit, offset, expand, filter, sort, clear) : undefined"
						/>
					</template>
				</CollapsibleSection>
			</template>
		</CollapsibleSection>
		<CollapsibleSection title="user.Tokens"
			:total-count="userSessionsStore.userSessionsCountByUser(userId)" :permission="!isNewId(userId)">
			<template #append-row>
				<FilterContainer class="my-4 flex gap-4" :filters="filterSession" :store-data="userSessionsStore.userSessionsByUser(userId)" />
				<Tableau :labels="labelTableauSession" :meta="{ key: 'session_id' }"
					:store-data="[userSessionsStore.userSessionsByUser(userId)]"
					:filters="filterSession"
					:total-count="userSessionsStore.userSessionsCountByUser(userId, filterSession)"
					:fetch-function="!isNewId(userId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => userSessionsStore.getUserSessionByInterval({ id_user: userId }, limit, offset, expand, filter, sort, clear) : undefined"
					:tableau-css="{ component: 'min-h-64 max-h-64', tr: 'transition duration-150 ease-in-out hover:bg-gray-200 even:bg-gray-10' }"
				/>
			</template>
		</CollapsibleSection>
		<CollapsibleSection title="user.LedPreferences" :permission="!isNewId(userId)" v-if="isOwnProfile()">
			<template #append-row>
				<p class="text-sm text-gray-500 mb-2">{{ $t('user.LedPreferencesLocal') }}</p>
				<div v-for="op in (['add', 'remove'] as const)" :key="op" class="flex items-center flex-wrap gap-4 mb-2">
					<span class="w-64 font-medium">{{ $t(op === 'add' ? 'user.LedPreferencesAdd' : 'user.LedPreferencesRemove') }}</span>
					<input type="color" v-model="ledPreferences[op].color" class="w-16 h-8" />
					<label class="flex items-center space-x-2">
						<span>{{ $t('store.LedTimeShow') }}</span>
						<input type="number" min="1" v-model.number="ledPreferences[op].timeshow" class="w-20 border rounded px-2 py-1" />
					</label>
					<select v-model.number="ledPreferences[op].animation" class="border rounded px-2 py-1">
						<option v-for="anim in LED_ANIMATIONS" :key="anim" :value="anim">{{ $t('store.LedAnimation' + anim) }}</option>
					</select>
				</div>
				<button type="button" @click="ledPreferencesSave" class="bg-blue-500 text-white px-4 py-2 rounded hover:bg-blue-600 text-sm">
					{{ $t('user.LedPreferencesSave') }}
				</button>
			</template>
		</CollapsibleSection>
		<CollapsibleSection title="user.PushNotifications"
			:total-count="userPushStore.userPushSubscriptionsCountByUser(userId)" :permission="!isNewId(userId)"
			v-if="configsStore.getStatusByKey('notif_web_push')">
			<template #append-row>
				<div v-if="notificationPermission === 'denied'" class="flex items-center gap-2 rounded-md bg-red-50 border border-red-200 px-4 py-3 text-sm text-red-700 mb-2">
					<i class="fa-solid fa-ban"></i>
					{{ $t('user.PushPermissionDenied') }}
				</div>
				<div v-if="pushSupported" class="flex flex-col gap-4 py-2">
					<div v-if="!pushSubscriptionId" class="flex items-end gap-3 flex-wrap">
						<div class="flex flex-col gap-1">
							<span class="text-sm font-medium text-gray-700">{{ $t('user.PushDeviceName') }}</span>
							<input v-model="pushDeviceName" type="text" maxlength="255"
								class="border border-gray-300 rounded px-3 py-1.5 text-sm focus:outline-none focus:ring-2 focus:ring-blue-400"
								:placeholder="$t('user.PushDeviceName')" />
						</div>
						<button @click="subscribePush" :disabled="pushLoading"
							class="bg-blue-500 text-white px-4 py-2 rounded hover:bg-blue-600 disabled:opacity-50 text-sm">
							{{ $t('user.PushSubscribe') }}
						</button>
					</div>
					<div v-else class="flex items-center gap-4 flex-wrap">
						<span class="text-green-600 font-medium text-sm">✓ {{ $t('user.PushSubscribed') }}</span>
						<button @click="unsubscribePush" :disabled="pushLoading"
							class="bg-red-500 text-white px-4 py-2 rounded hover:bg-red-600 disabled:opacity-50 text-sm">
							{{ $t('user.PushUnsubscribe') }}
						</button>
					</div>
				</div>
				<div v-else class="text-gray-500 italic text-sm py-2">
					{{ $t('user.PushNotSupported') }}
				</div>
				<div class="flex justify-end mb-2">
					<button @click="sendTestNotification"
						class="bg-yellow-500 text-white px-4 py-2 rounded hover:bg-yellow-600 text-sm">
						<i class="fa-solid fa-bell mr-1"></i>{{ $t('user.PushSendTest') }}
					</button>
					<button @click="sendTestEmailNotification"
						class="bg-yellow-500 text-white px-4 py-2 rounded hover:bg-yellow-600 text-sm">
						<i class="fa-solid fa-bell mr-1"></i>{{ $t('user.PushSendTestEmail') }}
					</button>
				</div>
				<Tableau :labels="labelTableauPushSubscriptions" :meta="{ key: 'id_user_push_subscription' }"
					:store-data="[userPushStore.userPushSubscriptionsByUser(userId)]"
					:total-count="userPushStore.userPushSubscriptionsCountByUser(userId)"
					:fetch-function="!isNewId(userId) ? (limit: number, offset: number, expand: string[], filter: RSQLFilter[], sort: RSQLSort, clear: boolean) => userPushStore.getUserPushSubscriptionByInterval({ id_user: userId }, limit, offset, expand, filter, sort, clear) : undefined"
					:tableau-css="{ component: 'min-h-32 max-h-64', tr: 'transition duration-150 ease-in-out hover:bg-gray-200 even:bg-gray-10' }"
				/>
			</template>
		</CollapsibleSection>
	</div>
	<div v-else>
		<div>{{ $t('user.Loading') }}</div>
	</div>
	<ModalDeleteConfirm :show-modal="userDeleteModalShow" @close-modal="userDeleteModalShow = false"
		:delete-action="userDelete" :text-title="'user.DeleteTitle'"
		:text-p="(authStore.user?.id_user !== Number(userId)) ? 'user.DeleteTextAdmin' : 'user.DeleteTextUser'"/>
</template>
