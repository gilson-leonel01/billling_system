.PHONY: up down logs test migrate lint
up:
	@test -f .env || cp .env.example .env
	docker compose up -d --build
down:
	docker compose down -v
logs:
	docker compose logs -f --tail=200
test:
	cd backend && dotnet test
migrate:
	cd backend && dotnet ef database update --project src/Billing.Api
lint:
	cd frontend && npm run lint
