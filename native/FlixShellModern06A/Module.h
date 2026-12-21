#pragma once

#include <windows.h>

// Laboratorio FLIX-SHELL-MODERN-06A.
// Server COM nativo per un prototipo IExplorerCommand.
// Non carica CLR, WPF o Flix.dll. La registrazione è solo nel manifest del pacchetto.

extern HMODULE g_module;
extern volatile LONG g_objects;
extern volatile LONG g_locks;

void ObjectCreated();
void ObjectDestroyed();
