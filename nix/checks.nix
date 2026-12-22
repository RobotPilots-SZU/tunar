{ inputs, ... }:
{
  perSystem =
    { config, pkgs, ... }:
    {
      checks = {
        rp-proto-has-tuning = pkgs.runCommand "check-rp-proto-tuning" { } ''
          test -f "${inputs.rp-proto}/proto/robotpilots/proto/tuning/tuning.proto"
          touch "$out"
        '';

        tunar = config.packages.tunar;
      };
    };
}
