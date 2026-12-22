// Screenshots of every page against the mock server, for review in CI artifacts.
// On the phone (the light pass) it also fails when anything sticks out on the right:
// every page must fit the screen without scrolling sideways. A table wider than the
// screen scrolls sideways in its own container, as Sonarr's: only that container must fit.
import { chromium } from 'playwright';

const base = process.env.BASE ?? 'http://localhost:5558';
const out = process.env.OUT ?? 'screenshots';
const pages = ['/networks', '/networks/s1', '/activity/queue', '/activity/history', '/settings', '/settings/downloads', '/settings/connect', '/settings/general', '/settings/ui', '/settings/apikeys', '/system/status', '/system/tasks', '/system/backup', '/system/events', '/system/logs/files', '/system/stats'];
// CHROMIUM=/path/to/chrome: a browser of the system instead of Playwright's own
const browser = await chromium.launch(process.env.CHROMIUM ? { executablePath: process.env.CHROMIUM } : {});

for (const [scheme, viewport] of [['dark', { width: 1440, height: 900 }], ['light', { width: 390, height: 844 }]]) {
  const phone = viewport.width < 768;
  const context = await browser.newContext({ viewport, colorScheme: scheme });
  const page = await context.newPage();
  page.on('pageerror', (error) => { console.error(error); process.exitCode = 1; });
  const shot = async (name) => {
    // two frames after the last change: taken right after a click, a screenshot can
    // still show the page as it was before it; transitions shown at their end
    await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    // a phone shows one screen at a time; the check below still covers the whole page
    await page.screenshot({ path: `${out}/${scheme}-${name}.png`, fullPage: !phone, animations: 'disabled' });
    if (!phone) {
      return;
    }
    const wide = await page.evaluate(() => {
      // a container that scrolls sideways only, as a table's (overflow-x set, overflow-y
      // hidden); not a vertical scroller such as the sidebar, whose overflow-x only
      // computes to auto from its overflow-y
      const scrollsSideways = (element) => {
        const style = getComputedStyle(element);
        return ['auto', 'scroll'].includes(style.overflowX) && style.overflowY === 'hidden';
      };
      const inScroller = (element) => {
        for (let parent = element.parentElement; parent && parent !== document.body; parent = parent.parentElement) {
          if (scrollsSideways(parent)) {
            return true;
          }
        }
        return false;
      };
      const found = [...document.querySelectorAll('body *')]
        .filter((element) => element.getBoundingClientRect().right > window.innerWidth + 1 && !inScroller(element))
        .slice(0, 5)
        .map((element) => `<${element.tagName.toLowerCase()} class="${element.className}"> ${Math.round(element.getBoundingClientRect().right)}px`);
      // the page itself
      const pageWidth = Math.max(document.documentElement.scrollWidth, document.body.scrollWidth);
      if (pageWidth > window.innerWidth + 1) {
        found.unshift(`the page: ${pageWidth}px`);
      }
      return found;
    });
    if (wide.length > 0) {
      console.error(`${name}: wider than the ${viewport.width}px screen:\n  ${wide.join('\n  ')}`);
      process.exitCode = 1;
    }
  };

  await page.goto(base + '/');
  await shot('login');
  // a wrong password: the error under the button
  await page.fill('#username', 'xdccgetarr');
  await page.fill('#password', 'wrong');
  await page.click('button[type=submit]');
  await page.waitForSelector('[role=alert]');
  await shot('login-error');
  await page.fill('#password', 'test');
  await page.click('button[type=submit]');
  await page.waitForSelector('#main-content');

  // nothing typed yet, then the known packets as the term is typed
  await page.waitForSelector('input[name=packetSearch]');
  await shot('search');
  await page.fill('input[name=packetSearch]', 'example movie');
  await page.waitForSelector('table');
  await shot('search-packets');
  // offline bots too, from the filter
  await page.getByRole('button', { name: 'Filter' }).click();
  await page.waitForSelector('[role=menu]');
  await shot('search-filter');
  await page.getByRole('menuitemradio', { name: 'All', exact: true }).click();
  await page.waitForSelector('text="Offline"');
  await shot('search-packets-offline');
  await page.getByRole('button', { name: 'Filter' }).click();
  await page.getByRole('menuitemradio', { name: 'Exclude Offline Bots' }).click();
  await page.waitForSelector('text="Offline"', { state: 'detached' });

  // the saved searches, as Sonarr's custom filters: run from the menu, listed, and one in its builder
  await page.getByRole('button', { name: 'Filter' }).click();
  await page.getByRole('menuitemradio', { name: 'example movie (> 2 GiB)' }).click();
  await page.waitForSelector('text=Larger than 2 GiB');
  await page.getByRole('button', { name: 'Filter' }).click();
  await page.waitForSelector('[role=menu]');
  await shot('search-saved');
  await page.getByRole('menuitem', { name: 'Custom Filters' }).click();
  await page.waitForSelector('[role=dialog]');
  await shot('search-custom-filters');
  await page.getByLabel('Edit Custom Filter, example movie (> 2 GiB)').click();
  await page.waitForSelector('#savedSearchTerm');
  await shot('search-custom-filter');
  await page.click('[role=dialog] >> text=Cancel');
  await page.click('[role=dialog] >> text=Close');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // the networks, when asked; a grab that worked and one that did not
  await page.getByRole('button', { name: 'Ask the networks' }).click();
  await page.waitForSelector('input[name=releaseFilter]');
  await shot('search-networks');
  await page.locator('tbody tr').nth(0).getByRole('button').click();
  await page.locator('tbody tr').nth(2).getByRole('button').click();
  await page.waitForSelector('[title="Added to download queue"]');
  await page.waitForSelector('[title="Unknown packet"]');
  await shot('search-grab');

  // nothing found: the networks can be asked from there
  await page.fill('input[name=packetSearch]', 'nothing like this');
  await page.waitForSelector("text=Couldn't find any results");
  await shot('search-no-results');

  for (const route of pages) {
    await page.goto(base + route);
    await page.waitForLoadState('networkidle');
    await shot(route.slice(1).replaceAll('/', '-'));
  }

  // a phone shows the top of the status page only: its disk space and about too
  if (phone) {
    await page.goto(base + '/system/status');
    await page.waitForLoadState('networkidle');
    await page.getByText('Disk Space', { exact: true }).evaluate((legend) => legend.scrollIntoView({ block: 'start' }));
    await shot('system-status-more');
  }

  // a task run now: its button spins, its run is first in the queue
  await page.goto(base + '/system/tasks');
  await page.click('button[aria-label="Run Remove Offline Bots"]');
  await page.waitForSelector('svg[class*="spinning"]');
  await shot('system-tasks-running');
  // the mock ends it 2 seconds later
  await page.waitForSelector('button[aria-label="Run Remove Offline Bots"]:not([aria-disabled="true"]):not([disabled])', { timeout: 10000 });

  // the stats of a week and a month: GB per day instead of MB/s, and the longer gap
  for (const range of ['week', 'month']) {
    await page.goto(`${base}/system/stats?range=${range}`);
    await page.waitForLoadState('networkidle');
    await shot(`system-stats-${range}`);
  }

  // a confirmation, as every removal and deletion asks for one
  await page.goto(base + '/activity/queue');
  await page.click('button[aria-label^="Remove "]');
  await page.waitForSelector('[role=dialog]');
  await shot('queue-remove');
  await page.click('[role=dialog] >> text=Close');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // a row selected: Remove Selected can be pressed
  await page.locator('tbody tr label').first().click();
  await page.waitForSelector('tbody tr input[type=checkbox]:checked');
  await shot('queue-selected');

  // the details of a job, in a modal
  await page.goto(base + '/activity/history');
  await page.locator('button[aria-label^="Details for "]').first().click();
  await page.waitForSelector('[role=dialog]');
  await shot('history-details');
  await page.click('[role=dialog] >> text=Close');

  // the levels the events can be filtered by
  await page.goto(base + '/system/events');
  await page.getByRole('button', { name: 'Filter' }).click();
  await page.waitForSelector('[role=menu]');
  await shot('events-filter');
  await page.keyboard.press('Escape');

  // the details of an event that failed: its message and the reason XG logged
  await page.locator('tbody tr', { hasText: 'Packet could not be downloaded' }).first().click();
  await page.waitForSelector('[role=dialog]');
  await shot('events-details');
  await page.click('[role=dialog] >> text=Close');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // the rows behind Show Advanced, and a change that is not saved yet
  await page.goto(base + '/settings/general');
  await page.getByTitle('Hidden, click to show').click();
  await page.waitForSelector('#webserverPort');
  await page.fill('#ircNick', 'xg-other');
  await shot('settings-general-advanced');
  // leaving asks first
  await page.getByLabel('Home').click();
  await page.waitForSelector('[role=dialog]');
  await shot('settings-general-unsaved');
  await page.click('[role=dialog] >> text=Stay and review changes');
  await page.getByTitle('Shown, click to hide').click();

  // the password, with a confirmation that does not match yet, and a file handler, in their modals
  await page.goto(base + '/settings/general');
  await page.getByRole('button', { name: 'Change Password' }).click();
  await page.waitForSelector('#currentPassword');
  await page.fill('#newPassword', 'a new password');
  await page.fill('#passwordConfirmation', 'a new pass');
  await shot('settings-password');
  await page.click('[role=dialog] >> text=Cancel');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });
  await page.getByLabel('Edit File Handler, \\.(rar|zip)$').click();
  await page.waitForSelector('#regex');
  await shot('settings-filehandler');
  await page.click('[role=dialog] >> text=Cancel');

  // the Security section, and the one question before a change that would lock this browser out
  await page.goto(base + '/settings/general');
  await page.locator('h2', { hasText: 'Security' }).evaluate((heading) => heading.scrollIntoView({ block: 'start' }));
  await shot('settings-security');
  await page.fill('#allowedHosts', 'xg.example.com');
  await page.selectOption('#authenticationRequired', 'disabledForLocalAddresses');
  await page.getByTitle('Save Changes').click();
  await page.waitForSelector('[role=dialog] >> text=Confirm Security Changes');
  await shot('settings-security-confirm');
  await page.click('[role=dialog] >> text=Cancel');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // Settings › UI: the other theme, the gradient header, and absolute dates in other formats on the
  // History, saved and applied at once; then XG's defaults again for the next pass
  await page.goto(base + '/settings/ui');
  await page.selectOption('#theme', scheme === 'dark' ? 'light' : 'dark');
  await page.selectOption('#headerColor', 'gradient');
  await page.selectOption('#timeFormat', 'h(:mm)a');
  await page.selectOption('#shortDateFormat', 'YYYY-MM-DD');
  await page.locator('label:has(#showRelativeDates)').click();
  await page.getByTitle('Save Changes').click();
  await page.waitForSelector('[title="No Changes"]');
  await shot('settings-ui-saved');
  await page.goto(base + '/activity/history');
  await page.waitForSelector('tbody td');
  await shot('history-ui-formats');
  await page.goto(base + '/settings/ui');
  await page.selectOption('#theme', 'auto');
  await page.selectOption('#headerColor', 'fullColor');
  await page.selectOption('#timeFormat', 'HH:mm');
  await page.selectOption('#shortDateFormat', 'MMM D YYYY');
  await page.locator('label:has(#showRelativeDates)').click();
  await page.getByTitle('Save Changes').click();
  await page.waitForSelector('[title="No Changes"]');

  // a key in its modal, as Sonarr's connections
  await page.goto(base + '/settings/apikeys');
  await page.getByLabel('Edit API Key, Prowlarr').click();
  await page.waitForSelector('[role=dialog]');
  await shot('apikeys-edit');
  await page.click('[role=dialog] >> text=Cancel');

  // adding a server, and a channel
  await page.goto(base + '/networks');
  await page.getByLabel('Add Server').click();
  await page.waitForSelector('[role=dialog]');
  await shot('networks-add');
  await page.click('[role=dialog] >> text=Cancel');
  await page.goto(base + '/networks/s1');
  await page.getByText('Add Channel').click();
  await page.waitForSelector('[role=dialog]');
  await shot('channels-add');
  await page.click('[role=dialog] >> text=Cancel');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // the bots of a channel, from its bot count
  await page.getByLabel('Bots of #example', { exact: true }).click();
  await page.getByText('EX|01|Film').waitFor();
  await shot('channels-bots');
  await page.click('[role=dialog] >> text=Close');
  await page.waitForSelector('[role=dialog]', { state: 'detached' });

  // the message a channel gets after the join, in its edit modal
  await page.getByLabel('Edit Channel, #example-film').click();
  await page.waitForSelector('#messageAfterConnect');
  await shot('channels-edit');
  await page.click('[role=dialog] >> text=Cancel');

  if (phone) {
    await page.click('#sidebar-toggle-button');
    await page.waitForTimeout(300);
    await page.screenshot({ path: `${out}/${scheme}-menu.png` });
  }
  // a new XG: the first-start Authentication Required modal, over the status page
  await context.addCookies([{ name: 'mockDefault', value: '1', url: base }]);
  await page.goto(`${base}/system/status`);
  await page.getByRole('dialog').getByLabel('Password Confirmation').waitFor();
  await shot('authentication-required');
  await context.clearCookies({ name: 'mockDefault' });

  await context.close();
}

await browser.close();
