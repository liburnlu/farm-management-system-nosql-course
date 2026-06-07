FROM python:3.12-slim

WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY relational-database-setup/seed-db.py ./relational-database-setup/
COPY data/ ./data/

WORKDIR /app/relational-database-setup

CMD ["python", "seed-db.py"]
