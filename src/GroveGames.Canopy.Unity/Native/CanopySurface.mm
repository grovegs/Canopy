// Copies the captured Game view into IOSurfaces that Canopy opens, and announces finished frames.
#import <AppKit/AppKit.h>
#import <IOSurface/IOSurface.h>
#import <Metal/Metal.h>
#include <atomic>
#include <mach/mach.h>
#include <mutex>
#include <string>
#include <servers/bootstrap.h>
#include <sys/socket.h>
#include "IUnityGraphics.h"
#include "IUnityGraphicsMetal.h"

static const int kSlots = 3;

// The same 24 bytes as GameMessage in GroveGames.Canopy.Host.
struct GameMessage { uint32_t kind, a, b, c; float x, y; };
static_assert(sizeof(GameMessage) == 24, "The wire format changed.");
enum : uint32_t { kSurfaces = 1, kFrame = 2 };

struct SurfaceMessage {
    mach_msg_header_t header;
    mach_msg_body_t body;
    mach_msg_port_descriptor_t ports[kSlots];
};

static IUnityGraphicsMetalV2* s_metal;
static std::mutex s_lock;
static std::string s_service;
static int s_socket = -1;
static id<MTLTexture> s_source;
static IOSurfaceRef s_surfaces[kSlots];
static id<MTLTexture> s_targets[kSlots];
static bool s_busy[kSlots];
static uint32_t s_generation;
static id<NSObject> s_activity;

static bool SendPorts() {
    mach_port_t service = MACH_PORT_NULL;
    if (bootstrap_look_up(bootstrap_port, s_service.c_str(), &service) != KERN_SUCCESS) return false;
    SurfaceMessage m = {};
    m.header.msgh_bits = MACH_MSGH_BITS_COMPLEX | MACH_MSGH_BITS(MACH_MSG_TYPE_COPY_SEND, 0);
    m.header.msgh_size = sizeof m;
    m.header.msgh_remote_port = service;
    m.body.msgh_descriptor_count = kSlots;
    for (int i = 0; i < kSlots; i++) {
        m.ports[i].name = IOSurfaceCreateMachPort(s_surfaces[i]);
        m.ports[i].disposition = MACH_MSG_TYPE_MOVE_SEND;
        m.ports[i].type = MACH_MSG_PORT_DESCRIPTOR;
    }
    kern_return_t sent = mach_msg(&m.header, MACH_SEND_MSG | MACH_SEND_TIMEOUT, sizeof m, 0, MACH_PORT_NULL, 200, MACH_PORT_NULL);
    if (sent != KERN_SUCCESS) mach_msg_destroy(&m.header);
    mach_port_deallocate(mach_task_self(), service);
    return sent == KERN_SUCCESS;
}

static void Send(uint32_t kind, uint32_t a, uint32_t b) {
    GameMessage m = {kind, a, b, 0, 0, 0};
    if (s_socket >= 0 && send(s_socket, &m, sizeof m, MSG_DONTWAIT) != sizeof m) s_socket = -1;
}

static void Announce() {
    if (!s_surfaces[0] || s_socket < 0) return;
    if (!SendPorts()) { NSLog(@"Canopy did not take the surfaces."); return; }
    Send(kSurfaces, (uint32_t)IOSurfaceGetWidth(s_surfaces[0]), (uint32_t)IOSurfaceGetHeight(s_surfaces[0]));
}

static void FreeSlots() {
    s_generation++;
    for (bool& busy : s_busy) busy = false;
}

static void HideWindow(NSWindow* window) {
    window.alphaValue = 0;
    window.ignoresMouseEvents = YES;
    window.hasShadow = NO;
}

static void ReadAlert(NSView* view, NSMutableArray<NSString*>* texts, NSMutableArray<NSButton*>* buttons) {
    if (view.hidden) return;
    if ([view isKindOfClass:[NSButton class]]) {
        NSButton* button = (NSButton*)view;
        bool isCheckBox = ((NSButtonCell*)button.cell).showsStateBy != NSNoCellMask;
        if (button.title.length > 0 && !isCheckBox) {
            // The default button comes first.
            if ([button.keyEquivalent isEqualToString:@"\r"]) [buttons insertObject:button atIndex:0];
            else [buttons addObject:button];
        }
        return;
    }
    if ([view isKindOfClass:[NSTextField class]] && ((NSTextField*)view).stringValue.length > 0) [texts addObject:((NSTextField*)view).stringValue];
    if ([view isKindOfClass:[NSTextView class]] && ((NSTextView*)view).string.length > 0) [texts addObject:((NSTextView*)view).string];
    for (NSView* child in view.subviews) ReadAlert(child, texts, buttons);
}

// Nobody sees the dialogs of a hidden Editor, so Canopy shows them and sends back which button to press. Progress windows are not alerts.
static void CheckAlert(NSString* directory) {
    static __weak NSWindow* asked;
    static NSString* identifier;
    NSString* question = [directory stringByAppendingPathComponent:@"dialog.json"];
    NSString* reply = [directory stringByAppendingPathComponent:@"dialog-answer"];
    NSFileManager* files = [NSFileManager defaultManager];
    NSWindow* window = NSApp.modalWindow;
    if (![NSStringFromClass([window class]) containsString:@"Alert"]) window = nil;

    if (identifier && (!window || window != asked)) {
        // The next dialog waits for the next check, so Canopy sees that this one is gone.
        [files removeItemAtPath:question error:nil];
        [files removeItemAtPath:reply error:nil];
        identifier = nil;
        return;
    }
    if (!window) return;

    NSMutableArray<NSString*>* texts = [NSMutableArray array];
    NSMutableArray<NSButton*>* buttons = [NSMutableArray array];
    ReadAlert(window.contentView, texts, buttons);

    if (!identifier) {
        if (buttons.count == 0) return;
        NSMutableArray<NSString*>* labels = [NSMutableArray array];
        for (NSButton* button in buttons) [labels addObject:button.title];
        NSString* created = [NSUUID UUID].UUIDString;
        NSData* json = [NSJSONSerialization dataWithJSONObject:@{@"id" : created, @"texts" : texts, @"buttons" : labels} options:0 error:nil];
        if (![json writeToFile:question atomically:YES]) return;
        identifier = created;
        asked = window;
        return;
    }

    NSArray<NSString*>* parts = [[NSString stringWithContentsOfFile:reply encoding:NSUTF8StringEncoding error:nil] componentsSeparatedByString:@" "];
    if (!parts) return;
    [files removeItemAtPath:reply error:nil];
    NSInteger index = parts.count == 2 && [parts[0] isEqualToString:identifier] ? parts[1].integerValue : -1;
    if (index >= 0 && index < (NSInteger)buttons.count) [buttons[index] performClick:nil];
}

static void UNITY_INTERFACE_API OnRenderEvent(int) {
    std::lock_guard<std::mutex> guard(s_lock);
    if (!s_metal || !s_targets[0] || s_socket < 0) return;
    int slot = 0;
    while (slot < kSlots && s_busy[slot]) slot++;
    if (slot == kSlots) return;
    s_busy[slot] = true;
    uint32_t generation = s_generation;
    // Unity may have an encoder open in its own buffer, so submit that one and copy in ours. Same queue, so in order.
    s_metal->CommitCurrentCommandBuffer();
    id<MTLCommandBuffer> buffer = [s_metal->CommandQueue() commandBuffer];
    id<MTLBlitCommandEncoder> blit = [buffer blitCommandEncoder];
    [blit copyFromTexture:s_source toTexture:s_targets[slot]];
    [blit endEncoding];
    [buffer addCompletedHandler:^(id<MTLCommandBuffer>) {
        std::lock_guard<std::mutex> inner(s_lock);
        if (generation == s_generation) Send(kFrame, (uint32_t)slot, 0);
    }];
    [buffer commit];
}

extern "C" {
void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* interfaces) {
    s_metal = interfaces->Get<IUnityGraphicsMetalV2>();
}

void UNITY_INTERFACE_EXPORT CanopySurface_SetSource(void* texture) {
    std::lock_guard<std::mutex> guard(s_lock);
    FreeSlots();
    s_source = (__bridge id<MTLTexture>)texture;
    for (int i = 0; i < kSlots; i++) {
        s_targets[i] = nil;
        if (s_surfaces[i]) { CFRelease(s_surfaces[i]); s_surfaces[i] = nullptr; }
    }
    if (!s_source) return;
    NSDictionary* properties = @{
        (id)kIOSurfaceWidth : @(s_source.width), (id)kIOSurfaceHeight : @(s_source.height),
        (id)kIOSurfaceBytesPerElement : @4, (id)kIOSurfacePixelFormat : @((uint32_t)'BGRA'),
    };
    MTLTextureDescriptor* descriptor = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:s_source.pixelFormat
        width:s_source.width height:s_source.height mipmapped:NO];
    descriptor.usage = MTLTextureUsageShaderRead | MTLTextureUsageRenderTarget;
    for (int i = 0; i < kSlots; i++) {
        s_surfaces[i] = IOSurfaceCreate((__bridge CFDictionaryRef)properties);
        s_targets[i] = [s_source.device newTextureWithDescriptor:descriptor iosurface:s_surfaces[i] plane:0];
    }
    Announce();
}

void UNITY_INTERFACE_EXPORT CanopySurface_SetService(const char* name) {
    std::lock_guard<std::mutex> guard(s_lock);
    s_service = name;
}

void UNITY_INTERFACE_EXPORT CanopySurface_SetSocket(int socket) {
    std::lock_guard<std::mutex> guard(s_lock);
    FreeSlots();
    s_socket = socket;
    if (socket < 0) return;
    int on = 1;
    setsockopt(socket, SOL_SOCKET, SO_NOSIGPIPE, &on, sizeof on);
    Announce();
}

void UNITY_INTERFACE_EXPORT CanopySurface_Release(int slot) {
    std::lock_guard<std::mutex> guard(s_lock);
    if (slot >= 0 && slot < kSlots) s_busy[slot] = false;
}

// macOS throttles an app nobody sees unless it declares latency-critical work. Main thread only.
void UNITY_INTERFACE_EXPORT CanopySurface_KeepAwake(int on) {
    if (on && !s_activity) {
        s_activity = [[NSProcessInfo processInfo] beginActivityWithOptions:NSActivityUserInitiated | NSActivityLatencyCritical
            reason:@"Showing the Game view in Canopy"];
    } else if (!on && s_activity) {
        [[NSProcessInfo processInfo] endActivity:s_activity];
        s_activity = nil;
    }
}

// The windows stay open, or the Game view would stop rendering. Main thread only.
void UNITY_INTERFACE_EXPORT CanopySurface_HideEditor(const char* directory) {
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
    NSString* path = @(directory);
    // Common modes, because an open dialog runs its own loop.
    [[NSRunLoop mainRunLoop] addTimer:[NSTimer timerWithTimeInterval:0.5 repeats:YES block:^(NSTimer*) { CheckAlert(path); }] forMode:NSRunLoopCommonModes];
}

UnityRenderingEvent UNITY_INTERFACE_EXPORT CanopySurface_RenderEvent() { return OnRenderEvent; }
}
