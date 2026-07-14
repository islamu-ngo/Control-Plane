# ABOUTME: Packages the networkless production environment validation job.
# ABOUTME: Rejects empty or known sample secrets before stateful and externally connected services start.

FROM busybox:1.37.0

COPY --chmod=0555 docker/production-validation/validate-production-environment.sh \
  /opt/event-control-plane/validate-production-environment.sh

ENTRYPOINT ["/bin/sh", "/opt/event-control-plane/validate-production-environment.sh"]
