{ pkgs, lib }:
lib.optionals pkgs.stdenv.hostPlatform.isLinux [
  pkgs.fontconfig
  pkgs.freetype
  pkgs.libGL
  pkgs.libICE
  pkgs.libSM
  pkgs.libX11
  pkgs.libXcursor
  pkgs.libXext
  pkgs.libXi
  pkgs.libXrandr
  pkgs.libxkbcommon
  pkgs.wayland
  pkgs.zlib
  pkgs.icu
  pkgs.openssl
]
