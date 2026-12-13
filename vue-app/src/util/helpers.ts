let apiKeyPromise: Promise<string> | null = null

function getApiKey() {
    if (apiKeyPromise) return apiKeyPromise

    const debugApiKey = new URLSearchParams(window.location.search).get(
        'urdApiKey',
    )

    if (debugApiKey) apiKeyPromise = Promise.resolve(debugApiKey)
    else if (window.HybridWebView) {
        apiKeyPromise = window.HybridWebView.InvokeDotNet('GetApiKey').then(
            (apiKey) => {
                if (typeof apiKey !== 'string' || apiKey.length === 0) {
                    throw new Error(
                        'The native app returned an invalid API key.',
                    )
                }

                return apiKey
            },
        )
    } else {
        apiKeyPromise = Promise.reject(
            new Error('Could not obtain an API key from the native app.'),
        )
    }

    return apiKeyPromise
}

async function apiFetch(path: string, init: RequestInit = {}) {
    const apiKey = await getApiKey()
    const headers = new Headers(init.headers)
    headers.set('X-Urd-Api-Key', apiKey)

    return fetch(`http://localhost:5001/api/${path}`, {
        ...init,
        headers,
    })
}

export async function get(path: string, signal?: AbortSignal) {
    const response = await apiFetch(path, {
        headers: { Accept: 'application/json' },
        signal,
        cache: 'no-store',
    })

    if (!response.ok) {
        throw new Error(`Request failed: ${response.status}`)
    }

    return response.json()
}

export async function waitForDataChanges(
    onChange: () => Promise<void>,
    signal: AbortSignal,
    initialVersion: number,
) {
    let version = initialVersion

    while (!signal.aborted) {
        try {
            const change = await get(`changes?since=${version}`, signal)

            if (change.version !== version) {
                await onChange()
                version = change.version
            }
        } catch (error) {
            if (signal.aborted) return

            console.error(
                'An error occurred while waiting for data changes:',
                error,
            )

            await new Promise((resolve) => setTimeout(resolve, 1000))
        }
    }
}

export async function patch(path: string, body: object) {
    const response = await apiFetch(path, {
        method: 'PATCH',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
    })

    if (!response.ok) {
        throw new Error(`Request failed: ${response.status}`)
    }

    // No content to parse
    if (response.status === 204) {
        return null
    }

    const text = await response.text()

    return text ? JSON.parse(text) : null
}

export async function post(path: string, body: object) {
    const response = await apiFetch(path, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
    })

    const responseText = await response.text()
    let result

    try {
        result = responseText ? JSON.parse(responseText) : null
    } catch {
        throw new Error(
            `The server returned a non-JSON response (${response.status} ${response.statusText}).`,
        )
    }

    if (!response.ok) {
        throw new Error(
            result?.error ??
                `Request failed: ${response.status} ${response.statusText}`,
        )
    }

    return result
}

export async function del(path: string) {
    const response = await apiFetch(path, {
        method: 'DELETE',
        headers: { Accept: 'application/json' },
    })

    if (!response.ok) {
        throw new Error(`Request failed: ${response.status}`)
    }

    // No content to parse
    if (response.status === 204) return null

    const text = await response.text()

    return text ? JSON.parse(text) : null
}
