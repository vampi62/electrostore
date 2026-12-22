// Complexity rule applied when a password is chosen (register, reset, change), not at login.
// Keep in sync with the API rule: PasswordRules.Pattern (electrostoreAPI/Constants/PasswordRules.cs).
// Any non alphanumeric character counts as special: the password is sent as JSON and hashed with BCrypt.
export const PASSWORD_PATTERN = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{8,}$/;

// BCrypt only hashes the first 72 bytes: keep in sync with PasswordRules.MaxBytes in the API.
export const PASSWORD_MAX_BYTES = 72;

// Counts UTF-8 bytes, not characters: an accented letter counts for 2 and an emoji for 4.
export const isPasswordSizeValid = (password?: string | null): boolean =>
	!password || new TextEncoder().encode(password).length <= PASSWORD_MAX_BYTES;
