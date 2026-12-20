{
  description = "Tunar - Cross-platform tuning host for rp-proto";

  inputs = {
    flake-parts.url = "github:hercules-ci/flake-parts";
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
    rp-proto = {
      url = "github:RobotPilots-SZU/rp-proto/feat/tuning";
      flake = false;
    };
  };

  outputs =
    inputs@{ flake-parts, ... }:
    flake-parts.lib.mkFlake { inherit inputs; } {
      systems = [
        "x86_64-linux"
        "aarch64-linux"
        "aarch64-darwin"
        "x86_64-darwin"
      ];
      imports = [
        ./nix/shells.nix
        ./nix/packages.nix
        ./nix/checks.nix
      ];
    };
}
