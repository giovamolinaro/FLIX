#pragma once

#include <windows.h>

bool PocExtensionAccepted(const wchar_t* extension);
HRESULT ValidateSourceFile(const wchar_t* filePath, bool protectOrdinarySource = false);
HRESULT LaunchFlix(const wchar_t* extension, const wchar_t* format, const wchar_t* filePath);
