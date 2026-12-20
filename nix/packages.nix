{ inputs, ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      packages = {
        rp-proto-src = pkgs.runCommand "rp-proto-tuning-src" { } ''
          mkdir -p "$out/proto/robotpilots/proto/tuning"
          cp "${inputs.rp-proto}/proto/robotpilots/proto/tuning/tuning.proto" \
            "$out/proto/robotpilots/proto/tuning/tuning.proto"
        '';
      };
    };
}
