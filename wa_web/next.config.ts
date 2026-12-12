import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // Self-contained server bundle (.next/standalone) for the Docker image on the VPS — see Dockerfile.
  output: "standalone",
};

export default nextConfig;
