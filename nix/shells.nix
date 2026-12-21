{ inputs, ... }:
{
  perSystem =
    { pkgs, lib, ... }:
    let
      dotnetSdk = pkgs.dotnetCorePackages.sdk_11_0;
      nativeRuntimeLibs = lib.optionals pkgs.stdenv.hostPlatform.isLinux [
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
      ];
    in
    {
      devShells.default = pkgs.mkShell {
        packages = [
          dotnetSdk
          pkgs.nuget-to-json
          pkgs.just
          pkgs.protobuf
          pkgs.git
        ];

        env = {
          DOTNET_ROOT = "${dotnetSdk}/share/dotnet";
          DOTNET_CLI_TELEMETRY_OPTOUT = "1";
          DOTNET_NOLOGO = "1";
          RP_PROTO_DIR = "${inputs.rp-proto}";
        }
        // lib.optionalAttrs pkgs.stdenv.hostPlatform.isLinux {
          LD_LIBRARY_PATH = lib.makeLibraryPath nativeRuntimeLibs;
          # Workaround for nixpkgs dotnet-sdk-11.0.100: libmscordaccore.so references
          # libunwind symbols (e.g. _Ux86_64_step) without listing it in DT_NEEDED,
          # causing vsdbg to fail with "Failed to load the .NET debugging services".
          LD_PRELOAD = "${pkgs.libunwind}/lib/libunwind-${pkgs.stdenv.hostPlatform.parsed.cpu.name}.so";
        };
      };
    };
}
