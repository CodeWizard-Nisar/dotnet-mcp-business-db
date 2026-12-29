# Build the console, then serve the files. Node is only needed for the build; what ships is a
# directory of static assets and nginx, which is why the runtime stage carries no toolchain.
FROM node:22-alpine AS build
WORKDIR /src

# Manifests first: this layer is only rebuilt when the dependencies change, not on every edit.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

FROM nginx:1.27-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/dist /usr/share/nginx/html

EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD wget -qO- http://localhost:8080/healthz || exit 1
