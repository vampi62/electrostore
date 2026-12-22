<script setup lang="ts">
import { ref } from "vue";
import { useRoute } from "vue-router";
import { Form, Field } from "vee-validate";
import { useI18n } from "vue-i18n";
import * as Yup from "yup";

import { useAuthStore, useConfigsStore } from "@/stores";
import { PASSWORD_PATTERN, PASSWORD_MAX_BYTES, isPasswordSizeValid } from "@/utils";

const { t } = useI18n();
const route = useRoute();
const configsStore = useConfigsStore();
const authStore = useAuthStore();

const showPassword = ref(false);

const token = route.query.token || "";
const email = route.query.email || "";

const schema = Yup.object().shape({
	email: Yup.string()
		.email(t("common.VResetPasswordEmailInvalid"))
		.required(t("common.VResetPasswordEmailRequired")),
	// 8 characters, 1 uppercase, 1 lowercase, 1 number, 1 special character
	password: Yup.string()
		.matches(PASSWORD_PATTERN, t("common.VResetPasswordPasswordRequirements"))
		.test("password-size", t("common.VResetPasswordPasswordTooLong", { count: PASSWORD_MAX_BYTES }), isPasswordSizeValid)
		.required(t("common.VResetPasswordPasswordRequired")),
	confirmPassword: Yup.string().oneOf([Yup.ref("password")], t("common.VResetPasswordPasswordMatch"))
		.matches(PASSWORD_PATTERN, t("common.VResetPasswordPasswordRequirements"))
		.required(t("common.VResetPasswordPasswordConfirmRequired")),
});

function onSubmit(values: Record<string, unknown>, { setErrors }: { setErrors: (errors: Record<string, string | undefined>) => void }) {
	const { email, token, password } = values as Record<string, string>;
	return authStore.resetPassword(email, token, password)
		.catch((error) => setErrors({ apiError: error }))
		.then(() => setErrors({ apiConfirm: t("common.VResetPasswordSuccess") }));
}
</script>

<template>
	<div class="max-w-lg mx-auto bg-white p-6 rounded shadow">
		<h2 class="text-2xl font-bold mb-4 mr-2">{{ $t('common.VResetPasswordTitle') }}</h2>

		<div v-if="configsStore.configs.loading" class="flex justify-center items-center">
			<div class="w-8 h-8 border-4 border-blue-500 border-t-transparent rounded-full animate-spin">
				<span class="sr-only">{{ $t('common.VResetPasswordLoading') }}</span>
			</div>
		</div>

		<div v-else-if="configsStore.getStatusByKey('notif_smtp')">
			<Form @submit="onSubmit" :validation-schema="schema" v-slot="{ errors, isSubmitting }">
				<!-- Email Field -->
				<div class="mb-4">
					<label class="block text-gray-700" for="email">{{ $t('common.VResetPasswordEmail') }}</label>
					<Field name="email" type="email"
						class="border border-gray-300 rounded w-full px-3 py-2 mt-1 bg-gray-100 focus:outline-none focus:ring focus:ring-blue-300"
						:class="{ 'border-red-500': errors.email }" :value="email" disabled />
					<div class="text-red-500 text-sm mt-1 min-h-5">{{ errors.email }}</div>
				</div>

				<!-- Hidden Token Field -->
				<Field name="token" type="hidden" :value="token" />

				<!-- New Password Field -->
				<div class="mb-4">
					<label class="block text-gray-700" for="password">{{ $t('common.VResetPasswordNewPassword') }}</label>
					<div class="relative">
						<Field name="password" :type="showPassword ? 'text' : 'password'"
							class="border border-gray-300 rounded w-full px-3 py-2 pr-10 mt-1 focus:outline-none focus:ring focus:ring-blue-300"
							:class="{ 'border-red-500': errors.password }" />
						<button type="button" @mouseup="showPassword = false" @mousedown="showPassword = true"
							class="absolute inset-y-0 right-0 pr-3 mt-1 flex items-center text-gray-600 hover:text-gray-800">
							<svg class="h-5 w-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
								<path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z" />
								<path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M2.458 12C3.732 7.943 7.523 5 12 5c4.478 0 8.268 2.943 9.542 7-1.274 4.057-5.064 7-9.542 7-4.477 0-8.268-2.943-9.542-7z" />
							</svg>
						</button>
					</div>
					<div class="text-red-500 text-sm mt-1 min-h-5">{{ errors.password }}</div>
				</div>

				<!-- Confirm New Password Field -->
				<div class="mb-4">
					<label class="block text-gray-700" for="confirmPassword">{{ $t('common.VResetPasswordConfirmNewPassword') }}</label>
					<div class="relative">
						<Field name="confirmPassword" :type="showPassword ? 'text' : 'password'"
							class="border border-gray-300 rounded w-full px-3 py-2 pr-10 mt-1 focus:outline-none focus:ring focus:ring-blue-300"
							:class="{ 'border-red-500': errors.confirmPassword }" />
						<button type="button" @mouseup="showPassword = false" @mousedown="showPassword = true"
							class="absolute inset-y-0 right-0 pr-3 mt-1 flex items-center text-gray-600 hover:text-gray-800">
							<svg class="h-5 w-5" fill="none" stroke="currentColor" viewBox="0 0 24 24">
								<path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z" />
								<path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M2.458 12C3.732 7.943 7.523 5 12 5c4.478 0 8.268 2.943 9.542 7-1.274 4.057-5.064 7-9.542 7-4.477 0-8.268-2.943-9.542-7z" />
							</svg>
						</button>
					</div>
					<div class="text-red-500 text-sm mt-1 min-h-5">{{ errors.confirmPassword }}
					</div>
				</div>

				<!-- Submit Button -->
				<div class="mb-4">
					<button class="bg-blue-500 text-white px-4 py-2 rounded hover:bg-blue-600 disabled:bg-blue-400"
						:disabled="isSubmitting">
						<span v-show="isSubmitting"
							class="w-4 h-4 border-2 border-white border-t-transparent rounded-full animate-spin mr-2 inline-block"></span>
						{{ $t('common.VResetPasswordSubmit') }}
					</button>
				</div>

				<!-- API Error/Confirmation Messages -->
				<div v-if="errors.apiError" class="bg-red-100 text-red-600 p-3 rounded mt-3">
					{{ errors.apiError }}
				</div>
				<div v-if="errors.apiConfirm" class="bg-green-100 text-green-600 p-3 rounded mt-3">
					{{ errors.apiConfirm }}
				</div>
			</Form>
		</div>

		<!-- SMTP Disabled Alert -->
		<div v-else class="bg-red-100 text-red-600 p-3 rounded">{{ $t('common.VResetPasswordSmtpDisabled') }}</div>

		<!-- Link to Login -->
		<div class="mt-4">
			<RouterLink to="/login" class="text-blue-500 hover:underline">{{ $t('common.VResetPasswordLoginLink') }}
			</RouterLink>
		</div>
	</div>
</template>
