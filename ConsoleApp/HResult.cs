using System;

namespace ConsoleApp;

public enum HResult : int
{
    // Sucesso
    S_OK = 0x00000000,
    S_FALSE = 0x00000001,

    // Erros genéricos
    E_ABORT = unchecked((int)0x80004004),
    E_ACCESSDENIED = unchecked((int)0x80070005),
    E_FAIL = unchecked((int)0x80004005),
    E_HANDLE = unchecked((int)0x80070006),
    E_INVALIDARG = unchecked((int)0x80070057),
    E_NOINTERFACE = unchecked((int)0x80004002),
    E_NOTIMPL = unchecked((int)0x80004001),
    E_OUTOFMEMORY = unchecked((int)0x8007000E),
    E_POINTER = unchecked((int)0x80004003),
    E_UNEXPECTED = unchecked((int)0x8000FFFF),

    // Win32 HRESULTs comuns
    ERROR_FILE_NOT_FOUND = unchecked((int)0x80070002),
    ERROR_PATH_NOT_FOUND = unchecked((int)0x80070003),
    ERROR_ACCESS_DENIED = unchecked((int)0x80070005),
    ERROR_INVALID_HANDLE = unchecked((int)0x80070006),
    ERROR_NOT_SUPPORTED = unchecked((int)0x80070032),
}
