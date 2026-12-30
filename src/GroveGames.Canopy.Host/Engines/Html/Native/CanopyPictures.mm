#import <IOSurface/IOSurface.h>
#import <Metal/Metal.h>
#include <mach/mach.h>
#include <node_api.h>
#include <servers/bootstrap.h>
#include <string>

static const int kSlots = 3;

struct SurfaceMessage {
    mach_msg_header_t header;
    mach_msg_body_t body;
    mach_msg_port_descriptor_t ports[kSlots];
};

static id<MTLDevice> s_device;
static id<MTLCommandQueue> s_queue;
static std::string s_service;
static IOSurfaceRef s_surfaces[kSlots];
static id<MTLTexture> s_targets[kSlots];
static napi_threadsafe_function s_copied;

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

static id<MTLTexture> CreateTexture(IOSurfaceRef surface) {
    MTLTextureDescriptor* descriptor = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatBGRA8Unorm
        width:IOSurfaceGetWidth(surface) height:IOSurfaceGetHeight(surface) mipmapped:NO];
    descriptor.usage = MTLTextureUsageShaderRead;
    return [s_device newTextureWithDescriptor:descriptor iosurface:surface plane:0];
}

static void OnCopied(napi_env env, napi_value callback, void*, void*) {
    if (!env) return;
    napi_value receiver;
    napi_get_undefined(env, &receiver);
    napi_call_function(env, receiver, callback, 0, nullptr, nullptr);
}

static napi_value ToValue(napi_env env, bool value) {
    napi_value result;
    napi_get_boolean(env, value, &result);
    return result;
}

static napi_value Start(napi_env env, napi_callback_info info) {
    size_t count = 2;
    napi_value arguments[2], name;
    napi_get_cb_info(env, info, &count, arguments, nullptr, nullptr);
    char service[256];
    size_t length = 0;
    napi_get_value_string_utf8(env, arguments[0], service, sizeof service, &length);
    s_service.assign(service, length);
    s_device = MTLCreateSystemDefaultDevice();
    s_queue = [s_device newCommandQueue];
    napi_create_string_utf8(env, "pictures", NAPI_AUTO_LENGTH, &name);
    bool isReady = napi_create_threadsafe_function(env, arguments[1], nullptr, name, 0, 1, nullptr, nullptr, nullptr, OnCopied, &s_copied) == napi_ok;
    if (isReady) napi_unref_threadsafe_function(env, s_copied);
    return ToValue(env, isReady && s_queue);
}

static napi_value Resize(napi_env env, napi_callback_info info) {
    @autoreleasepool {
        size_t count = 2;
        napi_value arguments[2];
        uint32_t width = 0, height = 0;
        napi_get_cb_info(env, info, &count, arguments, nullptr, nullptr);
        napi_get_value_uint32(env, arguments[0], &width);
        napi_get_value_uint32(env, arguments[1], &height);
        NSDictionary* properties = @{
            (id)kIOSurfaceWidth : @(width), (id)kIOSurfaceHeight : @(height),
            (id)kIOSurfaceBytesPerElement : @4, (id)kIOSurfacePixelFormat : @((uint32_t)'BGRA'),
        };
        bool isReady = true;
        for (int i = 0; i < kSlots; i++) {
            if (s_surfaces[i]) CFRelease(s_surfaces[i]);
            s_surfaces[i] = IOSurfaceCreate((__bridge CFDictionaryRef)properties);
            s_targets[i] = s_surfaces[i] ? CreateTexture(s_surfaces[i]) : nil;
            isReady = isReady && s_targets[i];
        }
        return ToValue(env, isReady && SendPorts());
    }
}

static napi_value Copy(napi_env env, napi_callback_info info) {
    @autoreleasepool {
        size_t count = 4, length = 0;
        napi_value arguments[4];
        void* handle = nullptr;
        uint32_t slot = 0, left = 0, top = 0;
        napi_get_cb_info(env, info, &count, arguments, nullptr, nullptr);
        napi_get_buffer_info(env, arguments[0], &handle, &length);
        napi_get_value_uint32(env, arguments[1], &slot);
        napi_get_value_uint32(env, arguments[2], &left);
        napi_get_value_uint32(env, arguments[3], &top);
        if (length != sizeof(IOSurfaceRef) || slot >= kSlots || !s_targets[slot]) return ToValue(env, false);
        id<MTLTexture> source = CreateTexture(*(IOSurfaceRef*)handle);
        id<MTLTexture> target = s_targets[slot];
        if (!source || source.width < left + target.width || source.height < top + target.height) return ToValue(env, false);
        id<MTLCommandBuffer> buffer = [s_queue commandBuffer];
        id<MTLBlitCommandEncoder> blit = [buffer blitCommandEncoder];
        [blit copyFromTexture:source sourceSlice:0 sourceLevel:0 sourceOrigin:MTLOriginMake(left, top, 0)
            sourceSize:MTLSizeMake(target.width, target.height, 1) toTexture:target destinationSlice:0 destinationLevel:0
            destinationOrigin:MTLOriginMake(0, 0, 0)];
        [blit endEncoding];
        [buffer addCompletedHandler:^(id<MTLCommandBuffer>) {
            napi_call_threadsafe_function(s_copied, nullptr, napi_tsfn_nonblocking);
        }];
        [buffer commit];
        return ToValue(env, true);
    }
}

NAPI_MODULE_INIT() {
    napi_property_descriptor properties[] = {
        {"start", nullptr, Start, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"resize", nullptr, Resize, nullptr, nullptr, nullptr, napi_default, nullptr},
        {"copy", nullptr, Copy, nullptr, nullptr, nullptr, napi_default, nullptr},
    };
    napi_define_properties(env, exports, 3, properties);
    return exports;
}
