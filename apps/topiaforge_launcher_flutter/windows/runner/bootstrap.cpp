#include <windows.h>

#include <cstdio>
#include <string>
#include <string_view>

namespace {

const wchar_t* ArgumentTail() {
  auto cursor = GetCommandLineW();
  if (*cursor == L'"') {
    ++cursor;
    while (*cursor && *cursor != L'"') {
      ++cursor;
    }
    if (*cursor) {
      ++cursor;
    }
  } else {
    while (*cursor && *cursor != L' ' && *cursor != L'\t') {
      ++cursor;
    }
  }
  return cursor;
}

int ReportLaunchError(bool open_launcher) {
  if (!open_launcher) {
    std::fputs("TopiaForge could not run its CLI. Extract the entire ZIP and "
               "keep TopiaForge.exe next to the launcher folder.\n",
               stderr);
    return 1;
  }
  MessageBoxW(nullptr,
              L"TopiaForge could not open the launcher. Extract the entire "
              L"ZIP and keep TopiaForge.exe next to the launcher folder.",
              L"TopiaForge", MB_OK | MB_ICONERROR);
  return 1;
}

BOOL WINAPI KeepWaitingForCli(DWORD event) {
  // The CLI also receives these events directly from the shared console.
  return event == CTRL_C_EVENT || event == CTRL_BREAK_EVENT;
}

}  // namespace

int wmain(int argc, wchar_t* argv[]) {
  constexpr std::wstring_view link_scheme = L"topiaforge:";
  const std::wstring_view first = argc > 1 ? argv[1] : L"";
  const bool open_launcher =
      argc == 1 ||
      (first.size() >= link_scheme.size() &&
       _wcsnicmp(first.data(), link_scheme.data(), link_scheme.size()) == 0);
  if (open_launcher) {
    // Older Windows versions may allocate a console before main is called.
    FreeConsole();
  }

  std::wstring executable(32768, L'\0');
  const auto capacity = static_cast<DWORD>(executable.size());
  const DWORD length =
      GetModuleFileNameW(nullptr, executable.data(), capacity);
  if (length == 0 || length >= capacity) {
    return ReportLaunchError(open_launcher);
  }
  executable.resize(length);
  const auto separator = executable.find_last_of(L"\\/");
  if (separator == std::wstring::npos) {
    return ReportLaunchError(open_launcher);
  }

  const auto directory = executable.substr(0, separator + 1) + L"launcher";
  const auto target = directory + (open_launcher ? L"\\topiaforge_launcher.exe"
                                                : L"\\topiaforge.exe");
  // Preserve quoting and the CLI caller's working directory.
  auto command_line = L"\"" + target + L"\"" + ArgumentTail();
  STARTUPINFOW startup = {};
  startup.cb = sizeof(startup);
  DWORD creation_flags = 0;
  if (!open_launcher) {
    startup.dwFlags = STARTF_USESTDHANDLES;
    startup.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
    startup.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE);
    startup.hStdError = GetStdHandle(STD_ERROR_HANDLE);
    SetConsoleCtrlHandler(KeepWaitingForCli, TRUE);
    DWORD process_id;
    if (GetConsoleProcessList(&process_id, 1) == 0) {
      creation_flags = CREATE_NO_WINDOW;
    }
  }
  PROCESS_INFORMATION child = {};
  if (!CreateProcessW(target.c_str(), command_line.data(), nullptr, nullptr,
                      !open_launcher, creation_flags, nullptr,
                      open_launcher ? directory.c_str() : nullptr, &startup,
                      &child)) {
    return ReportLaunchError(open_launcher);
  }
  CloseHandle(child.hThread);
  DWORD result = 0;
  if (!open_launcher &&
      (WaitForSingleObject(child.hProcess, INFINITE) != WAIT_OBJECT_0 ||
       !GetExitCodeProcess(child.hProcess, &result))) {
    result = 1;
  }
  CloseHandle(child.hProcess);
  return static_cast<int>(result);
}
