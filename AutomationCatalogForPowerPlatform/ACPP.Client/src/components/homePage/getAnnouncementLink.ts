// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

export function getAnnouncementLink(value?: string): string | undefined {
    if (!value) return undefined;

    try {
        const url = new URL(value);
        if (url.protocol === "https:" || url.protocol === "http:") return url.href;
    } catch (error) {
        if (!(error instanceof TypeError)) throw error;
    }

    return undefined;
}
