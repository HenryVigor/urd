/// <reference types="vite/client" />
/// <reference types="unplugin-vue-router/client" />
interface Window {
    HybridWebView?: {
        InvokeDotNet(methodName: string, parameters?: unknown[]): Promise<unknown>
    }
}
