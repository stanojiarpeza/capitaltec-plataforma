# Frontend React/Vite: se compila y lo sirve nginx, que además reenvía /api a la API (mismo origen para la cookie)
FROM node:22-alpine AS compilar
WORKDIR /app
COPY package*.json ./
RUN npm install
COPY . .
RUN npm run build

FROM nginx:1.27-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=compilar /app/dist /usr/share/nginx/html
EXPOSE 80
