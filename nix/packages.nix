{ inputs, ... }:
{
  perSystem =
    {
      config,
      pkgs,
      lib,
      ...
    }:
    let
      dotnetSdk = pkgs.dotnetCorePackages.sdk_11_0;
      nativeRuntimeLibs = import ./runtime-libs.nix { inherit pkgs lib; };
      src = lib.cleanSourceWith {
        src = ../.;
        filter =
          path: type:
          let
            baseName = baseNameOf path;
          in
          baseName != "bin"
          && baseName != "obj"
          && baseName != "out"
          && baseName != ".direnv"
          && baseName != ".git"
          && !(lib.hasPrefix "result" baseName);
      };
    in
    {
      packages = {
        rp-proto-src = pkgs.runCommand "rp-proto-tuning-src" { } ''
          mkdir -p "$out/proto/robotpilots/proto/tuning"
          cp "${inputs.rp-proto}/proto/robotpilots/proto/tuning/tuning.proto" \
            "$out/proto/robotpilots/proto/tuning/tuning.proto"
        '';

        tunar = pkgs.buildDotnetModule {
          pname = "tunar";
          version = "27.0.0a";

          inherit src;

          projectFile = "src/Tunar.App/Tunar.App.csproj";
          nugetDeps = ./deps.json;

          dotnet-sdk = dotnetSdk;
          dotnet-runtime = pkgs.dotnetCorePackages.runtime_11_0;
          selfContainedBuild = true;
          useAppHost = false;

          executables = [ "Tunar.App" ];

          nativeBuildInputs = [
            pkgs.protobuf
            pkgs.stdenv.cc
          ];
          buildInputs = [ pkgs.zlib ];
          runtimeDeps = nativeRuntimeLibs;

          env = {
            RP_PROTO_DIR = "${inputs.rp-proto}";
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            DOTNET_NOLOGO = "1";
          };

          dotnetFlags = [
            "-p:Protobuf_ProtocFullPath=${pkgs.protobuf}/bin/protoc"
          ];

          dotnetInstallFlags = [
            "-p:PublishAot=true"
            "-p:StripSymbols=true"
            "-p:DebugType=None"
            "-p:DebugSymbols=false"
          ];

          meta = {
            description = "Cross-platform tuning host for rp-proto";
            homepage = "https://github.com/RobotPilots-SZU/tunar";
            mainProgram = "Tunar.App";
            platforms = lib.platforms.unix;
          };
        };

        default = config.packages.tunar;
      };

      apps = {
        tunar = {
          type = "app";
          program = "${config.packages.tunar}/bin/Tunar.App";
          meta.description = "Run Tunar tuning host";
        };
        default = config.apps.tunar;
      };
    };
}
