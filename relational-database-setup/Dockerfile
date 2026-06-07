FROM python:3.12-slim

WORKDIR /app

COPY relational-database-setup/requirements.txt ./relational-database-setup/
RUN pip install --no-cache-dir -r relational-database-setup/requirements.txt

COPY relational-database-setup/seed-db.py ./relational-database-setup/
COPY data/ ./data/

WORKDIR /app/relational-database-setup

CMD ["python", "seed-db.py"]
