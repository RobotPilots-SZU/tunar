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
      checks = {
        rp-proto-has-tuning = pkgs.runCommand "check-rp-proto-tuning" { } ''
          test -f "${inputs.rp-proto}/proto/robotpilots/proto/tuning/tuning.proto"
          touch "$out"
        '';

        tunar-tests = pkgs.buildDotnetModule {
          pname = "tunar-tests";
          version = "27.0.0-a";

          inherit src;

          projectFile = [
            "tests/Tunar.Protocol.Tests/Tunar.Protocol.Tests.csproj"
            "tests/Tunar.Core.Tests/Tunar.Core.Tests.csproj"
            "tests/Tunar.ViewModels.Tests/Tunar.ViewModels.Tests.csproj"
          ];
          testProjectFile = [
            "tests/Tunar.Protocol.Tests/Tunar.Protocol.Tests.csproj"
            "tests/Tunar.Core.Tests/Tunar.Core.Tests.csproj"
            "tests/Tunar.ViewModels.Tests/Tunar.ViewModels.Tests.csproj"
          ];
          nugetDeps = ./deps.json;

          dotnet-sdk = dotnetSdk;
          dotnet-runtime = dotnetRuntime;

          nativeBuildInputs = [ pkgs.protobuf ];

          env = {
            RP_PROTO_DIR = "${inputs.rp-proto}";
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            DOTNET_NOLOGO = "1";
          };

          dotnetFlags = [
            "-p:Protobuf_ProtocFullPath=${pkgs.protobuf}/bin/protoc"
          ];

          doCheck = true;

          installPhase = ''
            runHook preInstall
            touch "$out"
            runHook postInstall
          '';
        };

        tunar = config.packages.tunar;
      };
    };
}
