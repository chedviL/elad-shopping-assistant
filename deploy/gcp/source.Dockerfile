# Carries one commit's files (`git archive`) into Cloud Build; used by deploy.ps1. Private registry only.
FROM busybox:1.37.0
COPY source.tar /src/source.tar
ENTRYPOINT ["sh", "-c", "tar -xf /src/source.tar -C /workspace"]
