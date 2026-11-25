#----------------------------------------------------------------
# Generated CMake target import file for configuration "Release".
#----------------------------------------------------------------

# Commands may need to know the format version.
set(CMAKE_IMPORT_FILE_VERSION 1)

# Import target "mdbx::mdbx" for configuration "Release"
set_property(TARGET mdbx::mdbx APPEND PROPERTY IMPORTED_CONFIGURATIONS RELEASE)
set_target_properties(mdbx::mdbx PROPERTIES
  IMPORTED_LOCATION_RELEASE "${_IMPORT_PREFIX}/lib/x86_64-linux-gnu/libmdbx.so"
  IMPORTED_SONAME_RELEASE "libmdbx.so"
  )

list(APPEND _cmake_import_check_targets mdbx::mdbx )
list(APPEND _cmake_import_check_files_for_mdbx::mdbx "${_IMPORT_PREFIX}/lib/x86_64-linux-gnu/libmdbx.so" )

# Commands beyond this point should not need to know the version.
set(CMAKE_IMPORT_FILE_VERSION)
