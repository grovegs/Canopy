// Hides starting Editors until their Canopy package takes over. Canopy stops this script when the Editor is ready.
ObjC.import('AppKit')
function run() {
  const started = $.NSDate.date
  const known = {}
  for (const a of editors()) known[a.processIdentifier] = true
  while (true) {
    for (const a of editors()) {
      if (known[a.processIdentifier]) continue // never touch an Editor that was already open
      if (Number(a.activationPolicy) !== 1 && !a.hidden) a.hide
    }
    const pause = -started.timeIntervalSinceNow < 60 ? 0.01 : 0.25
    $.NSRunLoop.currentRunLoop.runUntilDate($.NSDate.dateWithTimeIntervalSinceNow(pause))
  }
}
function editors() {
  return $.NSRunningApplication.runningApplicationsWithBundleIdentifier('com.unity3d.UnityEditor5.x').js
}
