/**
 * Lightweight browser client for talking to Vatech.EzDent.LocalBridge
 * running on the clinic X-ray acquisition laptop (http://127.0.0.1:47892).
 */
export class EzDentWebBridgeClient {
  constructor(options = {}) {
    this.baseUrl = (options.baseUrl || "http://127.0.0.1:47892").replace(/\/+$/, "");
    this.apiKey = options.apiKey || "";
  }

  _headers() {
    const headers = { "Content-Type": "application/json" };
    if (this.apiKey) {
      headers["X-Bridge-Api-Key"] = this.apiKey;
    }
    return headers;
  }

  async getHealth() {
    const response = await fetch(`${this.baseUrl}/health`, {
      method: "GET",
      headers: this._headers()
    });
    if (!response.ok) {
      throw new Error(`Bridge health check failed (${response.status})`);
    }
    return response.json();
  }

  async openPatient(patient) {
    const response = await fetch(`${this.baseUrl}/api/patients/open`, {
      method: "POST",
      headers: this._headers(),
      body: JSON.stringify(patient)
    });

    const data = await response.json();
    if (!response.ok || !data.success) {
      throw new Error(data.errorMessage || data.error || "Failed to launch EzDent-i");
    }
    return data;
  }

  async getRecentExports(count = 20) {
    const response = await fetch(`${this.baseUrl}/api/exports/recent?count=${encodeURIComponent(count)}`, {
      method: "GET",
      headers: this._headers()
    });
    if (!response.ok) {
      throw new Error(`Failed to fetch recent exports (${response.status})`);
    }
    return response.json();
  }

  getExportFileUrl(fileName) {
    return `${this.baseUrl}/api/exports/file?name=${encodeURIComponent(fileName)}`;
  }
}
