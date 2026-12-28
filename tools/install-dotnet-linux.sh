#!/usr/bin/env bash
# The pinned SDK archive includes the matching .NET and ASP.NET runtimes.
set -euo pipefail
version=10.0.405
runtime=10.0.16
sha512=04194d97c08e371b9a91fa0617ad23dc6b228d3f7c776201c01af1433d569f95f3f30c88c6617c3bbc70f54eb8b4c4333a8b02bdb3ec80fb684dce54e2a37da5
destination="$RUNNER_TEMP/dotnet-$version"
test ! -e "$destination"
stage=$(mktemp -d "$RUNNER_TEMP/dotnet-stage.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
curl --fail --location --silent --show-error --retry 3 \
  "https://builds.dotnet.microsoft.com/dotnet/Sdk/$version/dotnet-sdk-$version-linux-x64.tar.gz" -o "$stage/sdk.tar.gz"
echo "$sha512  $stage/sdk.tar.gz" | sha512sum --check
mkdir "$stage/sdk"
tar -xzf "$stage/sdk.tar.gz" -C "$stage/sdk"
test "$(DOTNET_ROOT="$stage/sdk" "$stage/sdk/dotnet" --version)" = "$version"
runtimes=$(DOTNET_ROOT="$stage/sdk" "$stage/sdk/dotnet" --list-runtimes)
grep -Fqx "Microsoft.NETCore.App $runtime [$stage/sdk/shared/Microsoft.NETCore.App]" <<< "$runtimes"
grep -Fqx "Microsoft.AspNetCore.App $runtime [$stage/sdk/shared/Microsoft.AspNetCore.App]" <<< "$runtimes"
mv "$stage/sdk" "$destination"
