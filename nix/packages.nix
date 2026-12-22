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
      useBinaryDotnet = pkgs.stdenv.hostPlatform.system == "aarch64-linux";
      dotnetSdk =
        if useBinaryDotnet then
          pkgs.dotnetCorePackages.sdk_11_0-bin
        else
          pkgs.dotnetCorePackages.sdk_11_0;
      dotnetRuntime =
        if useBinaryDotnet then
          pkgs.dotnetCorePackages.runtime_11_0-bin
        else
          pkgs.dotnetCorePackages.runtime_11_0;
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
          version = "27.0.0-b";

          inherit src;

          projectFile = "src/Tunar.App/Tunar.App.csproj";
          testProjectFile = [
            "tests/Tunar.Protocol.Tests/Tunar.Protocol.Tests.csproj"
            "tests/Tunar.Core.Tests/Tunar.Core.Tests.csproj"
            "tests/Tunar.ViewModels.Tests/Tunar.ViewModels.Tests.csproj"
          ];
          nugetDeps = ./deps.json;

          dotnet-sdk = dotnetSdk;
          dotnet-runtime = dotnetRuntime;
          selfContainedBuild = true;
          doCheck = true;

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
          ]
          ++ lib.optionals pkgs.stdenv.hostPlatform.isDarwin [
            "-p:SysRoot=${pkgs.apple-sdk.sdkroot}"
            "-p:UseLdClassicXCodeLinker=false"
          ];

          dotnetInstallFlags = [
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
