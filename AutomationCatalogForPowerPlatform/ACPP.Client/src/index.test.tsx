// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { act, render, waitFor } from '@testing-library/react';
import { createRoot } from 'react-dom/client';
import { app } from '@microsoft/teams-js';
import { useLoggingService } from './hooks/useLoggingService';

jest.mock('react-dom/client', () => {
  const actual = jest.requireActual('react-dom/client');
  return { ...actual, createRoot: jest.fn(actual.createRoot) };
});
jest.mock('@microsoft/teams-js', () => ({
  app: {
    initialize: jest.fn().mockResolvedValue(undefined),
    getContext: jest.fn().mockResolvedValue({
      app: { sessionId: 'session', theme: 'default' },
      user: { id: 'user' },
    }),
    registerOnThemeChangeHandler: jest.fn(),
    notifyAppLoaded: jest.fn(),
    notifySuccess: jest.fn(),
    notifyFailure: jest.fn(),
  },
}));
jest.mock('./components/appContainer/AppContainer', () => () => null);
jest.mock('./i18n', () => ({}));
jest.mock('./index.css', () => ({}));
jest.mock('./hooks/useLoggingService', () => ({ useLoggingService: jest.fn() }));

it('does not initialize the Teams session again when a render replaces the logging callback', async () => {
  const setTabInfo = jest.fn();
  const trackEvent = jest.fn();
  const rootRender = jest.fn();
  jest.mocked(createRoot).mockReturnValueOnce({ render: rootRender, unmount: jest.fn() });
  const logger = jest.mocked(useLoggingService);
  logger.mockImplementation(() => ({
    setTabInfo,
    trackEvent: (...args) => trackEvent(...args),
    trackException: jest.fn(),
    setCurrentPage: jest.fn(),
  }));
  await import('./index');

  render(rootRender.mock.calls[0][0]);
  await waitFor(() => expect(trackEvent).toHaveBeenCalledWith('SESSION_START', expect.anything()));

  const previousRenderCount = logger.mock.calls.length;
  const [[changeTheme]] = jest.mocked(app.registerOnThemeChangeHandler).mock.calls;
  act(() => changeTheme('dark'));
  expect(logger.mock.calls.length).toBeGreaterThan(previousRenderCount);
  expect(setTabInfo).toHaveBeenCalledTimes(1);
  expect(trackEvent).toHaveBeenCalledTimes(1);
});
