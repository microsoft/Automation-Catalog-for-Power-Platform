// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { BearerTokenAuthProvider, createApiClient } from '@microsoft/teamsfx';
import { useMemo } from 'react';
import { authentication } from '@microsoft/teams-js';


const getAccessToken = async () => {
    const token = await authentication.getAuthToken();
    
    if (token === undefined) {
        throw new Error('Failed to get initial token');
    }
    return token;
};

export const useAuth = (baseUrl: string, _scope?: string) => {
    const httpClient = useMemo(() => {
        const httpClient = createApiClient(
            baseUrl,
            new BearerTokenAuthProvider(getAccessToken)
        );
        return httpClient;
    }, [baseUrl]);
    return [httpClient];
}

