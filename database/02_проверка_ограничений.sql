-- =====================================================================================
--  ИНФОРМАЦИОННАЯ СИСТЕМА СЕТИ ВЕНДИНГОВЫХ АППАРАТОВ
--  Файл: 02_проверка_ограничений.sql
--
--  Назначение: демонстрация работы ограничений целостности, реализованных средствами SQL
--  (CHECK, UNIQUE, FOREIGN KEY, триггеры). Скрипт ничего не изменяет в базе:
--  все проверки выполняются внутри транзакции, которая в конце отменяется (ROLLBACK).
--
--  ПОРЯДОК ПРИМЕНЕНИЯ:
--    1) База данных должна быть создана скриптами 00_... и 01_...
--    2) Подключитесь к vending_db и выполните этот файл целиком
--       (pgAdmin: Query Tool -> Open File -> F5; psql: -f 02_проверка_ограничений.sql).
--    3) В результате появится таблица с перечнем проверок и итогом «ПРОЙДЕНО / НЕ ПРОЙДЕНО».
--
--  Ожидаемый итог: 20 из 20 проверок пройдено.
-- =====================================================================================

BEGIN;

CREATE TEMP TABLE check_result (
    n           int PRIMARY KEY,
    check_name  text,
    expected    text,
    actual      text,
    passed      boolean
);

-- Вспомогательная функция: выполняет оператор и ожидает, что СУБД отклонит его
CREATE OR REPLACE FUNCTION pg_temp.expect_error(p_n int, p_name text, p_sql text, p_expected text)
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    BEGIN
        EXECUTE p_sql;
        INSERT INTO check_result VALUES
            (p_n, p_name, p_expected, 'НЕ ПРОЙДЕНО: ограничение не сработало, операция выполнена', false);
    EXCEPTION WHEN OTHERS THEN
        INSERT INTO check_result VALUES
            (p_n, p_name, p_expected, 'ПРОЙДЕНО: ' || SQLERRM, SQLERRM ILIKE '%' || p_expected || '%');
    END;
END;
$$;

-- Базовый корректный INSERT торгового автомата (от него отталкиваются проверки)
-- manufacture_date = CURRENT_DATE - 100, commissioned_date = CURRENT_DATE - 90,
-- created_date = CURRENT_DATE - 80, last_verification_date = CURRENT_DATE - 10, интервал 6 мес.

-- 1. Дублирование серийного номера
SELECT pg_temp.expect_error(1, 'Дубликат серийного номера',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'UVF-2023-00011', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 2)$q$,
'ТА с таким серийным номером уже существует');

-- 2. Дублирование инвентарного номера
SELECT pg_temp.expect_error(2, 'Дубликат инвентарного номера',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'ТА-00001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 2)$q$,
'ТА с таким инвентарным номером уже существует');

-- 3. Дата ввода в эксплуатацию раньше даты изготовления
SELECT pg_temp.expect_error(3, 'Дата ввода в эксплуатацию раньше даты изготовления',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 101, CURRENT_DATE - 80, 2)$q$,
'chk_machine_commissioned');

-- 4. Дата ввода в эксплуатацию позже даты внесения в систему
SELECT pg_temp.expect_error(4, 'Дата ввода в эксплуатацию позже даты внесения в систему',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 70, CURRENT_DATE - 80, 2)$q$,
'chk_machine_commissioned');

-- 5. Дата последней поверки раньше даты изготовления
SELECT pg_temp.expect_error(5, 'Дата последней поверки раньше даты изготовления',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        last_verification_date, verification_interval_months, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, CURRENT_DATE - 101, 6, 2)$q$,
'Дата последней поверки не может быть раньше даты изготовления');

-- 6. Дата последней поверки позже текущей даты
SELECT pg_temp.expect_error(6, 'Дата последней поверки позже текущей даты',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        last_verification_date, verification_interval_months, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, CURRENT_DATE + 1, 6, 2)$q$,
'Дата последней поверки не может быть позже текущей даты');

-- 7. Дата инвентаризации раньше даты изготовления
SELECT pg_temp.expect_error(7, 'Дата инвентаризации раньше даты изготовления',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        inventory_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, CURRENT_DATE - 101, 2)$q$,
'Дата инвентаризации не может быть раньше даты изготовления');

-- 8. Дата инвентаризации позже текущей даты
SELECT pg_temp.expect_error(8, 'Дата инвентаризации позже текущей даты',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        inventory_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, CURRENT_DATE + 1, 2)$q$,
'Дата инвентаризации не может быть позже текущей даты');

-- 9. Ресурс ТА - не положительное число
SELECT pg_temp.expect_error(9, 'Ресурс ТА не положительный',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        resource_hours, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 0, 2)$q$,
'chk_machine_resource');

-- 10. Дата следующего ремонта/обслуживания не позже даты внесения ТА в систему
SELECT pg_temp.expect_error(10, 'Дата следующего ремонта не позже даты внесения в систему',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        next_service_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, CURRENT_DATE - 80, 2)$q$,
'chk_machine_next_service');

-- 11, 12. Время обслуживания вне диапазона 1..20 часов
SELECT pg_temp.expect_error(11, 'Время обслуживания меньше 1 часа',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 0)$q$,
'chk_machine_service_hours');

SELECT pg_temp.expect_error(12, 'Время обслуживания больше 20 часов',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 21)$q$,
'chk_machine_service_hours');

-- 13. Межповерочный интервал указан без даты последней поверки
SELECT pg_temp.expect_error(13, 'Межповерочный интервал без даты последней поверки',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
        verification_interval_months, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 6, 2)$q$,
'chk_machine_interval_need');

-- 14. Статус из списка выбора, которого нет в справочнике
SELECT pg_temp.expect_error(14, 'Несуществующий статус ТА (внешний ключ)',
$q$INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 99, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 2)$q$,
'machine_status');

-- 15. Модем уже привязан к другому ТА
SELECT pg_temp.expect_error(15, 'Повторная привязка модема к другому ТА',
$q$INSERT INTO vending_machine (name, company_id, model_id, modem_id, status_id, connection_type_id, location_address,
        serial_number, inventory_number, manufacture_date, commissioned_date, created_date, service_duration_hours)
   VALUES ('Тест', 2, 1, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
           CURRENT_DATE - 100, CURRENT_DATE - 90, CURRENT_DATE - 80, 2)$q$,
'uq_machine_modem');

-- 16. Сумма продажи не равна количеству * цене
SELECT pg_temp.expect_error(16, 'Сумма продажи не равна количеству × цене',
$q$INSERT INTO sale (machine_id, product_id, quantity, unit_price, amount, sale_at, payment_method_id)
   VALUES (1, 1, 2, 100.00, 150.00, now(), 1)$q$,
'chk_sale_amount');

-- 17. Показания счётчика в протоколе больше 65000
SELECT pg_temp.expect_error(17, 'Показания счётчика больше 65000',
$q$INSERT INTO inspection_protocol (work_order_id, machine_id, engineer_id, protocol_type, inspected_at,
        location_name, model_name, engineer_name, checklist, counter_value)
   VALUES (1, 1, 3, 'planned', now(), 'БЦ «Омега»', 'Foodbox 2', 'Кузнецов А.П.', '{}'::jsonb, 65001)$q$,
'chk_protocol_counter');

-- 18. Приоритет заявки вне диапазона 1..5
SELECT pg_temp.expect_error(18, 'Приоритет заявки вне диапазона 1..5',
$q$INSERT INTO work_order (number, machine_id, type_id, status_id, priority, scheduled_date, duration_hours)
   VALUES ('ЗН-TEST-01', 1, 1, 1, 9, CURRENT_DATE, 2)$q$,
'chk_work_order_priority');

-- 19. Списание ТМЦ сверх остатка (триггер)
SELECT pg_temp.expect_error(19, 'Списание ТМЦ сверх остатка на складе',
$q$INSERT INTO tmc_movement (item_id, movement_type, quantity)
   SELECT item_id, 'out', quantity + 1000 FROM tmc_item ORDER BY item_id LIMIT 1$q$,
'Недостаточно ТМЦ на складе');

-- 20. Положительная проверка: расчёт даты следующей поверки = дата последней поверки + интервал
DO $$
DECLARE
    v_next date;
BEGIN
    INSERT INTO vending_machine (name, company_id, model_id, status_id, connection_type_id, location_address,
            serial_number, inventory_number, manufacture_date, commissioned_date, created_date,
            last_verification_date, verification_interval_months, service_duration_hours)
       VALUES ('Тест', 2, 1, 1, 1, 'г. Москва, ул. Тестовая, д. 1', 'TEST-SN-001', 'TEST-INV-001',
               DATE '2025-01-10', DATE '2025-05-01', CURRENT_DATE - 80, DATE '2025-05-01', 6, 2);
    SELECT next_verification_date INTO v_next FROM vending_machine WHERE serial_number = 'TEST-SN-001';
    INSERT INTO check_result VALUES
        (20, 'Расчёт даты следующей поверки (01.05.2025 + 6 мес.)', '01.11.2025',
         CASE WHEN v_next = DATE '2025-11-01' THEN 'ПРОЙДЕНО: ' ELSE 'НЕ ПРОЙДЕНО: ' END || to_char(v_next, 'DD.MM.YYYY'),
         v_next = DATE '2025-11-01');
EXCEPTION WHEN OTHERS THEN
    INSERT INTO check_result VALUES
        (20, 'Расчёт даты следующей поверки (01.05.2025 + 6 мес.)', '01.11.2025', 'НЕ ПРОЙДЕНО: ' || SQLERRM, false);
END;
$$;

-- Итог
SELECT n AS "№", check_name AS "Проверка", expected AS "Ожидается", actual AS "Фактически", passed AS "OK"
FROM check_result ORDER BY n;

SELECT count(*) FILTER (WHERE passed) || ' из ' || count(*) || ' проверок пройдено' AS "Итог"
FROM check_result;

ROLLBACK;   -- все изменения отменяются, база остаётся в исходном состоянии
