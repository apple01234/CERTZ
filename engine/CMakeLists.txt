cmake_minimum_required(VERSION 3.16)
project(SERTZ_Oath_Engine LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# 1. C++ 엔진 단위 테스트 (engine/test.cpp)
# world.inc는 node engine/build.mjs --test 실행 시 자동 생성됩니다.
add_executable(sertz_engine_test
    test.cpp
)
target_include_directories(sertz_engine_test PRIVATE ${CMAKE_CURRENT_SOURCE_DIR})

# 2. Windows x64 데스크톱 런처 (MinGW-w64 / MSVC)
if(WIN32)
    add_executable(SERTZ-Oath WIN32
        win32_launcher.cpp
    )
    target_link_libraries(SERTZ-Oath PRIVATE ws2_32 shell32)
    if(MINGW)
        target_compile_options(SERTZ-Oath PRIVATE -municode -O2 -Wall -Wextra)
        target_link_options(SERTZ-Oath PRIVATE -municode -static -static-libgcc -static-libstdc++ -s)
    endif()
endif()
