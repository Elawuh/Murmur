"use strict";
// Shows notifications, and brings the chat to the front when one is clicked. Nothing is kept for later.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", e => e.waitUntil(self.clients.claim()));
self.addEventListener("notificationclick", e => {
  e.notification.close();
  e.waitUntil((async () => {
    const page = (await self.clients.matchAll({ type: "window", includeUncontrolled: true }))[0];
    if (!page) return self.clients.openWindow("/");
    page.postMessage({ open: e.notification.data });
    await page.focus();
  })());
});
