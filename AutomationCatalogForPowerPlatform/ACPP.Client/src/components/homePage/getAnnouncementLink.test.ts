// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

import { getAnnouncementLink } from './getAnnouncementLink';

test('preserves web announcement links', () => {
    expect(getAnnouncementLink('https://example.com/announcement?id=1')).toBe('https://example.com/announcement?id=1');
});

test.each(['javascript:void(0)', 'data:text/plain,announcement', '//example.com', 'not a URL'])(
    'omits an unsupported or malformed announcement link: %s',
    value => expect(getAnnouncementLink(value)).toBeUndefined()
);
