// Hands IOSurfaces to another process through a Mach service. Only the receiver of the ports can open them.
#pragma once
#include <IOSurface/IOSurface.h>
#include <mach/mach.h>
#include <servers/bootstrap.h>
#include <string.h>

#define CANOPY_SERVICE "gs.grove.canopy.spike.surfaces"
#define CANOPY_SLOTS 3

typedef struct {
    mach_msg_header_t header;
    mach_msg_body_t body;
    mach_msg_port_descriptor_t ports[CANOPY_SLOTS];
} SurfaceMessage;

static inline bool SendSurfaces(IOSurfaceRef const* surfaces) {
    mach_port_t service = MACH_PORT_NULL;
    if (bootstrap_look_up(bootstrap_port, CANOPY_SERVICE, &service) != KERN_SUCCESS) return false;
    SurfaceMessage m;
    memset(&m, 0, sizeof m);
    m.header.msgh_bits = MACH_MSGH_BITS_COMPLEX | MACH_MSGH_BITS(MACH_MSG_TYPE_COPY_SEND, 0);
    m.header.msgh_size = sizeof m;
    m.header.msgh_remote_port = service;
    m.body.msgh_descriptor_count = CANOPY_SLOTS;
    for (int i = 0; i < CANOPY_SLOTS; i++) {
        m.ports[i].name = IOSurfaceCreateMachPort(surfaces[i]);
        m.ports[i].disposition = MACH_MSG_TYPE_MOVE_SEND;
        m.ports[i].type = MACH_MSG_PORT_DESCRIPTOR;
    }
    kern_return_t sent = mach_msg(&m.header, MACH_SEND_MSG | MACH_SEND_TIMEOUT, sizeof m, 0, MACH_PORT_NULL, 200, MACH_PORT_NULL);
    mach_port_deallocate(mach_task_self(), service);
    return sent == KERN_SUCCESS;
}
