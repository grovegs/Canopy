ObjC.import('AppKit')
ObjC.import('unistd')
function run() {
  const started = $.NSDate.date
  const known = {}
  for (const a of editors()) known[a.processIdentifier] = true
  const canopy = $.getppid()
  while ($.getppid() === canopy) {
    for (const a of editors()) {
      if (known[a.processIdentifier]) continue
      if (Number(a.activationPolicy) !== 1 && !a.hidden) a.hide
    }
    const pause = -started.timeIntervalSinceNow < 60 ? 0.01 : 0.25
    $.NSRunLoop.currentRunLoop.runUntilDate($.NSDate.dateWithTimeIntervalSinceNow(pause))
  }
}
function editors() {
  return $.NSRunningApplication.runningApplicationsWithBundleIdentifier('com.unity3d.UnityEditor5.x').js
}
