# syntax=docker/dockerfile:1

# ---- Build the static site ----
FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json .npmrc ./
# Exact versions from the lock file; install scripts are disabled (supply-chain hardening).
RUN npm ci --ignore-scripts
COPY . .
RUN npm run build

# ---- Serve with nginx as a non-root user (listens on 8080) ----
FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime
COPY nginx/default.conf /etc/nginx/conf.d/default.conf
COPY nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
