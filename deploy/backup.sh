#!/bin/sh
# Her gün BACKUP_HOUR'da (İstanbul saati) veritabanının sıkıştırılmış yedeğini alır,
# görselleri arşivler ve BACKUP_KEEP_DAYS günden eski yedekleri siler.
# Geri yükleme:  gunzip -c backups/magaza-YYYYMMDD-HHMM.sql.gz | docker compose exec -T postgres psql -U magaza -d magaza
set -eu

KEEP="${BACKUP_KEEP_DAYS:-14}"
HOUR="${BACKUP_HOUR:-3}"

backup() {
  stamp=$(date +%Y%m%d-%H%M)
  tmp="/backups/.magaza-$stamp.sql.gz.tmp"
  echo "[yedek] $stamp başladı"
  # --clean --if-exists: geri yüklerken mevcut tabloların üzerine yazar
  pg_dump --clean --if-exists --no-owner | gzip -9 > "$tmp"
  mv "$tmp" "/backups/magaza-$stamp.sql.gz"
  tar -czf "/backups/media-$stamp.tar.gz" -C /media . 2>/dev/null || true
  find /backups -name 'magaza-*.sql.gz' -mtime +"$KEEP" -delete
  find /backups -name 'media-*.tar.gz' -mtime +"$KEEP" -delete
  echo "[yedek] tamamlandı: magaza-$stamp.sql.gz ($(du -h "/backups/magaza-$stamp.sql.gz" | cut -f1))"
}

# İlk açılışta bir yedek al (kurulumun çalıştığını hemen görmek için), sonra her gün belirlenen saatte.
backup
while true; do
  now=$(date +%s)
  next=$(date -d "$(date +%Y-%m-%d) $HOUR:00:00" +%s 2>/dev/null || echo 0)
  [ "$next" -le "$now" ] && next=$((next + 86400))
  [ "$next" -le 86400 ] && next=$((now + 86400)) # date -d desteklenmiyorsa 24 saatte bir
  sleep $((next - now))
  backup || echo "[yedek] HATA" >&2
done
