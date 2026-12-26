// osascript -l JavaScript hide-launch.js PROJECT: hides the Editor from the moment it starts until the
// plugin takes over (it switches the app to the accessory policy, 1). Needs no permission.
ObjC.import('AppKit')
function run(argv) {
  const started = $.NSDate.date
  const known = {}
  for (const a of ids()) known[a.processIdentifier] = true
  console.log('ready')
  while (-started.timeIntervalSinceNow < 60) {
    for (const a of ids()) {
      if (known[a.processIdentifier]) continue // never touch an Editor that was already open
      if (Number(a.activationPolicy) === 1) return 'handed over'
      if (!a.hidden) a.hide
    }
    $.NSRunLoop.currentRunLoop.runUntilDate($.NSDate.dateWithTimeIntervalSinceNow(0.01))
  }
  return 'timed out'
}
function ids() {
  return $.NSRunningApplication.runningApplicationsWithBundleIdentifier('com.unity3d.UnityEditor5.x').js
}
