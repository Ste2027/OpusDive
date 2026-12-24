"use strict";
// Shows what the PC sends while the app is closed. It keeps nothing.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", e => e.waitUntil(self.clients.claim()));
self.addEventListener("push", e => {
  let m = {};
  try { m = e.data.json(); } catch { }
  e.waitUntil(self.registration.showNotification(String(m.t || "OpusDive"), { body: String(m.b || ""), icon: "/icon.png", badge: "/icon.png" }));
});
self.addEventListener("notificationclick", e => {
  e.notification.close();
  e.waitUntil(self.clients.matchAll({ type: "window" }).then(all => all.length ? all[0].focus() : self.clients.openWindow("/")));
});
