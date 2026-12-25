export class ApiError extends Error {
    constructor(code, message) {
        super(message);
        this.code = code;
    }
}

/** Every call returns the room's new state, or throws an ApiError with a message for the player. */
export function createApi(code, csrfToken) {
    async function call(method, path, body) {
        let response;
        try {
            response = await fetch(`/api/rooms/${encodeURIComponent(code)}${path}`, {
                method,
                headers: { "Content-Type": "application/json", "X-CSRF-Token": csrfToken },
                body: body === undefined ? undefined : JSON.stringify(body),
            });
        } catch {
            throw new ApiError("offline", "النت قطع. اتأكد من الاتصال وجرّب تاني.");
        }

        const data = await response.json().catch(() => null);
        if (response.ok && data) return data;
        throw new ApiError(data?.code ?? "unknown", data?.message ?? "الطلب ماوصلش. حدّث الصفحة وكمّل من مكانك.");
    }

    return {
        load: () => call("GET", ""),
        send: (path, body = {}) => call("POST", path, body),
    };
}
