// Host half of SurfacePorts.h, called from .NET.
#include "SurfacePorts.h"

static mach_port_t s_port;

__attribute__((visibility("default"))) int CanopyHost_Listen(void) {
    return bootstrap_check_in(bootstrap_port, CANOPY_SERVICE, &s_port);
}

// Fills surfaces with +1 references. Returns 0, or the Mach error.
__attribute__((visibility("default"))) int CanopyHost_Receive(IOSurfaceRef* surfaces) {
    struct { SurfaceMessage message; mach_msg_trailer_t trailer; } m;
    kern_return_t result = mach_msg(&m.message.header, MACH_RCV_MSG | MACH_RCV_TIMEOUT, 0, sizeof m, s_port, 1000, MACH_PORT_NULL);
    if (result != KERN_SUCCESS) return result;
    for (int i = 0; i < CANOPY_SLOTS; i++) {
        surfaces[i] = IOSurfaceLookupFromMachPort(m.message.ports[i].name);
        mach_port_deallocate(mach_task_self(), m.message.ports[i].name);
        if (!surfaces[i]) return -1;
    }
    return 0;
}
