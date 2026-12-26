// Copies Unity's captured frame into IOSurfaces another process can open, and announces finished frames.
// Every message is 32 bytes: u32 kind, u32 a, u64 b, u32 c, u32 d, u32 e, u32 f (little-endian).
#import <AppKit/AppKit.h>
#import <IOSurface/IOSurface.h>
#import <Metal/Metal.h>
#include <atomic>
#include <mach/mach_time.h>
#include <mutex>
#include <sys/socket.h>
#include <unistd.h>
#include "IUnityGraphics.h"
#include "IUnityGraphicsMetal.h"
#include "SurfacePorts.h"

static const int kSlots = 3;
struct Message { uint32_t kind, a; uint64_t b; uint32_t c, d, e, f; };
enum { MsgSurfaces = 1, MsgFrame = 2 };

static IUnityGraphicsMetalV2* s_metal;
static std::mutex s_lock;
static int s_socket = -1;
static id<MTLTexture> s_source;
static IOSurfaceRef s_surfaces[kSlots];
static id<MTLTexture> s_targets[kSlots];
static std::atomic<bool> s_busy[kSlots];
static std::atomic<uint64_t> s_frames, s_skipped;
static id<NSObject> s_activity;

static void SendLocked(const Message& m) {
    if (s_socket >= 0 && send(s_socket, &m, sizeof m, 0) != sizeof m) s_socket = -1;
}

static void AnnounceSurfacesLocked() {
    if (!s_surfaces[0] || s_socket < 0) return;
    if (!SendSurfaces(s_surfaces)) { NSLog(@"Canopy: the host did not take the surfaces"); return; }
    SendLocked({MsgSurfaces, (uint32_t)IOSurfaceGetWidth(s_surfaces[0]), 0, (uint32_t)IOSurfaceGetHeight(s_surfaces[0]), 0, 0, 0});
}

extern "C" {
void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* interfaces) {
    s_metal = interfaces->Get<IUnityGraphicsMetalV2>();
}

// The texture must stay alive until the next call. Recreates the shared surfaces.
void UNITY_INTERFACE_EXPORT CanopySurface_SetSource(void* texture) {
    std::lock_guard<std::mutex> guard(s_lock);
    s_source = (__bridge id<MTLTexture>)texture;
    for (int i = 0; i < kSlots; i++) {
        s_targets[i] = nil;
        if (s_surfaces[i]) { CFRelease(s_surfaces[i]); s_surfaces[i] = nullptr; }
        s_busy[i] = false;
    }
    if (!s_source) return;
    NSDictionary* properties = @{
        (id)kIOSurfaceWidth : @(s_source.width), (id)kIOSurfaceHeight : @(s_source.height),
        (id)kIOSurfaceBytesPerElement : @4, (id)kIOSurfacePixelFormat : @((uint32_t)'BGRA'),
    };
    MTLTextureDescriptor* d = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:s_source.pixelFormat
        width:s_source.width height:s_source.height mipmapped:NO];
    d.usage = MTLTextureUsageShaderRead | MTLTextureUsageRenderTarget;
    for (int i = 0; i < kSlots; i++) {
        s_surfaces[i] = IOSurfaceCreate((__bridge CFDictionaryRef)properties);
        s_targets[i] = [s_source.device newTextureWithDescriptor:d iosurface:s_surfaces[i] plane:0];
    }
    AnnounceSurfacesLocked();
}

void UNITY_INTERFACE_EXPORT CanopySurface_SetSocket(int fd) {
    std::lock_guard<std::mutex> guard(s_lock);
    s_socket = fd;
    for (int i = 0; i < kSlots; i++) s_busy[i] = false;
    if (fd >= 0) {
        int on = 1;
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &on, sizeof on);
        AnnounceSurfacesLocked();
    }
}

void UNITY_INTERFACE_EXPORT CanopySurface_Release(int slot) {
    if (slot >= 0 && slot < kSlots) s_busy[slot] = false;
}

// macOS naps and throttles an unfocused Editor unless it declares latency-critical work.
void UNITY_INTERFACE_EXPORT CanopySurface_KeepAwake(int on) {
    if (on && !s_activity)
        s_activity = [[NSProcessInfo processInfo] beginActivityWithOptions:NSActivityUserInitiated | NSActivityLatencyCritical
            reason:@"Streaming the Game view to Canopy"];
    else if (!on && s_activity) { [[NSProcessInfo processInfo] endActivity:s_activity]; s_activity = nil; }
}

// Keeps every Editor window ordered in, so the Game view still renders, but invisible and click-through,
// and drops the Dock icon. Main thread only.
static void HideWindow(NSWindow* window) {
    window.alphaValue = 0;
    window.ignoresMouseEvents = YES;
    window.hasShadow = NO;
}
void UNITY_INTERFACE_EXPORT CanopySurface_HideEditor() {
    static id observer;
    if (observer) return;
    [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
    for (NSWindow* window in NSApp.windows) HideWindow(window);
    observer = [[NSNotificationCenter defaultCenter] addObserverForName:NSWindowDidUpdateNotification object:nil queue:nil
        usingBlock:^(NSNotification* note) {
            NSWindow* window = note.object;
            if (window.alphaValue > 0) HideWindow(window);
        }];
    if (NSApp.hidden) [NSApp unhideWithoutActivation];
}

void UNITY_INTERFACE_EXPORT CanopySurface_Stats(uint64_t* frames, uint64_t* skipped) { *frames = s_frames; *skipped = s_skipped; }

static void UNITY_INTERFACE_API OnRenderEvent(int) {
    std::lock_guard<std::mutex> guard(s_lock);
    if (!s_source || s_socket < 0) return;
    int slot = -1;
    for (int i = 0; i < kSlots; i++) if (!s_busy[i]) { slot = i; break; }
    if (slot < 0) { s_skipped++; return; }
    s_busy[slot] = true;
    uint64_t number = ++s_frames;
    // Unity may still be encoding into its own buffer, so submit that and copy in one of ours. Same queue, so in order.
    s_metal->CommitCurrentCommandBuffer();
    id<MTLCommandBuffer> buffer = [s_metal->CommandQueue() commandBuffer];
    id<MTLBlitCommandEncoder> blit = [buffer blitCommandEncoder];
    [blit copyFromTexture:s_source toTexture:s_targets[slot]];
    [blit endEncoding];
    [buffer addCompletedHandler:^(id<MTLCommandBuffer>) {
        std::lock_guard<std::mutex> inner(s_lock);
        SendLocked({MsgFrame, (uint32_t)slot, number, 0, 0, 0, 0});
    }];
    [buffer commit];
}
UnityRenderingEvent UNITY_INTERFACE_EXPORT CanopySurface_RenderEvent() { return OnRenderEvent; }
}
