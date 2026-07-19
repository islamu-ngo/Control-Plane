# ABOUTME: Packages the networkless production environment validation job.
# ABOUTME: Rejects empty or known sample secrets before stateful and externally connected services start.

FROM busybox:1.37.0@sha256:9532d8c39891ca2ecde4d30d7710e01fb739c87a8b9299685c63704296b16028

COPY --chmod=0555 docker/production-validation/validate-production-environment.sh \
  /opt/event-control-plane/validate-production-environment.sh

USER 65532:65532
ENTRYPOINT ["/bin/sh", "/opt/event-control-plane/validate-production-environment.sh"]
