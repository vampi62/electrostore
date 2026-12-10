// Helper function to convert ISO datetime to datetime-local format
export function convertDateTimeForInput(value: unknown) {
	if (!value || typeof value !== "string") {
		return value;
	}
	// Check if it's an ISO datetime string with 'T' and timezone info
	if (value.includes("T") && (value.includes("Z") || value.includes("+") || value.match(/T\d{2}:\d{2}:\d{2}/))) {
		// Extract yyyy-MM-ddThh:mm format (remove seconds, milliseconds, and timezone)
		const match = value.match(/^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2})/);
		return match ? match[1] : value;
	}
	return value;
}
