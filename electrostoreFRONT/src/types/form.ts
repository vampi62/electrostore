import type { MaybeRef } from "vue";
import type { StateTree } from "pinia";
import type { Schema } from "yup";
import type { FetchFunction } from "@/types/fetch";

// yup schema returned by the schemaBuilder of a form
export type FormSchema = Schema;

// helper functions of a view used in the conditions of the labels (func.hasPermission([2]))
export type FormFunction = Record<string, (...args: never[]) => unknown>;

// option of a select / multi-checkbox: the label, or the label with its state
export type FormOption = string | { label: string; disabled?: boolean; hidden?: boolean };

export type FormOptions = Record<string | number, FormOption>;

export type FormTableauColumn = { key: string; label: string; type: string, options?: MaybeRef<FormOptions> };

export interface FormLabel {
	// key in the storeData for the field
	key: string;
	// translation key for the label
	label: string;
	text?: string;
	// input type, e.g. 'text', 'number', 'select', 'checkbox', 'password', 'textarea', 'computed', 'custom', 'fetch-select', 'fetch-input' (recherche + valeur libre)
	type?: string;
	// JavaScript expressions evaluated to enable / show the field
	enableCondition?: string;
	showCondition?: string;
	typeData?: string;
	placeholder?: string;
	// displayed by type: "computed", a computed can be given
	value?: MaybeRef<string | number | boolean | null>;
	loading?: MaybeRef<boolean>;
	// select inputs: { [value]: option }
	options?: MaybeRef<FormOptions>;
	sort?: "asc" | "desc";
	// textarea inputs
	rows?: number;
	// type: "fetch-select", fetchStore holds the elements to select, fetchStoreKey is the field displayed and fetchValueKey the field stored
	fetchStore?: StateTree;
	fetchStoreKey?: string;
	fetchValueKey?: string;
	fetchFunction?: FetchFunction;

	onUpdateFunction?: (payload: unknown) => void;

	columns?: FormTableauColumn[];
	requiredFields?: number;
}
