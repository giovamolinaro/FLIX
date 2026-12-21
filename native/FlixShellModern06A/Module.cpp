#include "Module.h"

HMODULE g_module = nullptr;
volatile LONG g_objects = 0;
volatile LONG g_locks = 0;

void ObjectCreated()
{
    InterlockedIncrement(&g_objects);
}

void ObjectDestroyed()
{
    InterlockedDecrement(&g_objects);
}
