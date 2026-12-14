// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import AppContainer from './components/appContainer/AppContainer';
import './index.css';
import { FluentProvider, teamsDarkTheme, teamsHighContrastTheme, teamsLightTheme } from '@fluentui/react-components';
import { app } from '@microsoft/teams-js';
import { QueryClient, QueryClientProvider } from 'react-query';
import './i18n';
import i18n from './i18n';
import { AppContext } from './common/contexts/AppContext';
import { CenteredSpinner } from './components/centeredSpinner/centeredSpinner';
import { DEEPLINK_CAMPAIGNID, DEEPLINK_CARDUNIQUENAME, DEEPLINK_SHOWCARDPREVIEW, DEEPLINK_SOURCE, DEEPLINK_TARGETCOMPONENTID } from './common/helpers/Constants';
import { customParse } from './common/helpers/CardDeeplinkHelper';
import { DeepLinkContext } from './common/contexts/DeeplinkContext';
import { EventTypes, ITeamsTabInfo } from './common/models/LoggingServiceTypes';
import { LoggerContext } from './common/contexts/LoggerContext';
import { useLoggingService } from './hooks/useLoggingService';

/**
 * The main app which handles the initialization of the app
 */
const Main = () => {
  const { trackEvent, trackException, setCurrentPage, setTabInfo } = useLoggingService();
  const [appEnv, setAppEnv] = useState<string>("prod");
  const [deepLinkInfo, setDeepLinkInfo] = useState<any>({
    cardUniqueName: undefined,
    source: undefined,
    campaignId: undefined,
    targetComponentId: undefined,
  });

  const [context, setContext] = useState<app.Context>();
  const initializedSession = useRef<{ context: app.Context; appEnv: string }>();
  const [themeName, setThemeName] = useState('default');
  const theme = themeName === 'dark' ? teamsDarkTheme : themeName === 'contrast' ? teamsHighContrastTheme : teamsLightTheme;

  useEffect(() => {
    let active = true;
    app.initialize()
      .then(() => app.getContext())
      .then(teamsContext => {
        if (!active) return;
        setThemeName(teamsContext.app.theme);
        setContext(teamsContext);
        app.registerOnThemeChangeHandler(name => {
          if (active) setThemeName(name);
        });
        app.notifyAppLoaded();
        app.notifySuccess();
      })
      .catch(error => {
        if (active) app.notifyFailure(error);
      });
    return () => { active = false; };
  }, []);

  const extractsubPageIdJson = useCallback((subPageId: string) => {
    let subPageIdJson: any;
    if (subPageId.includes("'")) {
      subPageIdJson = JSON.parse(subPageId.replace(/'/g, '"'));
    }
    else {
      subPageIdJson = customParse(subPageId.replace(/'/g, ''));
    }
    return subPageIdJson;
  }, []);

  useEffect(() => {
    if (context?.app?.locale && context.app.locale !== i18n.language) i18n.changeLanguage(context.app.locale);
  }, [context]);

  useEffect(() => {
    if (!context) return;
    if (initializedSession.current?.context === context && initializedSession.current.appEnv === appEnv) return;
    initializedSession.current = { context, appEnv };

    if (context.page?.subPageId) {
      try {
        const subPageIdJson = extractsubPageIdJson(context.page.subPageId);
        if (subPageIdJson) {
          setDeepLinkInfo({
            cardUniqueName: subPageIdJson[DEEPLINK_CARDUNIQUENAME] ?? subPageIdJson[DEEPLINK_SHOWCARDPREVIEW],
            source: subPageIdJson[DEEPLINK_SOURCE],
            campaignId: subPageIdJson[DEEPLINK_CAMPAIGNID],
            targetComponentId: subPageIdJson[DEEPLINK_TARGETCOMPONENTID],
          });
        }
      } catch (error) {
        app.notifyFailure(error);
      }
    }
    const tabInfo: ITeamsTabInfo = {
      tabUser: context.user?.id,
      teamsSession: context.app.sessionId,
      appEnvironment: appEnv
    };
    setTabInfo(tabInfo);
    trackEvent("SESSION_START", {
      ...tabInfo,
      eventName: "UserSessionStart",
      eventType: EventTypes.USER_EVENT,
      eventDetails: {
        TeamsSessionId: context.app.sessionId,
        UserId: context.user?.id
      }
    });
  }, [context, appEnv, extractsubPageIdJson, setTabInfo, trackEvent]);

  useEffect(() => {
    const urlWithParams = new URL(window.location.href);
    if (urlWithParams.searchParams.size > 0) {
      const env = urlWithParams.searchParams.get("env");
      if (env) {
        setAppEnv(env);
      }
    }
  }, []);

  const queryClient = useMemo(() => {
    return new QueryClient();
  }, []);

  const renderContent = useCallback(() => {
    return context ? (
      <Suspense fallback={<CenteredSpinner />}>
        <FluentProvider theme={theme}>
          <QueryClientProvider client={queryClient}>
            <AppContext.Provider value={{ appEnv }}>
              <DeepLinkContext.Provider value={{ ...deepLinkInfo, clearContext: setDeepLinkInfo }}>
                <LoggerContext.Provider value={{ trackEvent, trackException, setCurrentPage }}>
                  <AppContainer />
                </LoggerContext.Provider>
              </DeepLinkContext.Provider>
            </AppContext.Provider>
          </QueryClientProvider>
        </FluentProvider>
      </Suspense>
    ) : (
      <CenteredSpinner />
    );
  }, [theme, context, queryClient, appEnv, deepLinkInfo, trackEvent, trackException, setCurrentPage]);

  return renderContent();
};

const container = document.getElementById('root');
const root = createRoot(container!);
root.render(<Main />);

