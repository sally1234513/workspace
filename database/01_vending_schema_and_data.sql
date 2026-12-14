-- =====================================================================================
--  ИНФОРМАЦИОННАЯ СИСТЕМА СЕТИ ВЕНДИНГОВЫХ АППАРАТОВ
--  База данных: PostgreSQL 13+ (проверено на PostgreSQL 15)
--  Файл: 01_vending_schema_and_data.sql
--
--  Назначение: создание схемы БД (3НФ), ограничений целостности, триггеров,
--  представлений и начальных тестовых данных.
--
--  ПОРЯДОК ПРИМЕНЕНИЯ:
--    1) Создайте пустую базу данных vending_db (скрипт 00_create_database.sql).
--    2) Подключитесь к vending_db и выполните этот файл целиком.
--
--  ВНИМАНИЕ: скрипт удаляет ранее созданные им объекты (таблицы, представления,
--  функции) и загружает данные заново. Другие объекты БД не затрагиваются.
-- =====================================================================================

BEGIN;

-- -------------------------------------------------------------------------------------
-- 0. Очистка (для повторного запуска скрипта)
-- -------------------------------------------------------------------------------------
DROP VIEW IF EXISTS v_machine_maintenance CASCADE;
DROP VIEW IF EXISTS v_product_sales_propensity CASCADE;
DROP VIEW IF EXISTS v_machine_inventory_status CASCADE;
DROP VIEW IF EXISTS v_machine_details CASCADE;

DROP TABLE IF EXISTS note_attachment CASCADE;
DROP TABLE IF EXISTS note CASCADE;
DROP TABLE IF EXISTS inspection_protocol CASCADE;
DROP TABLE IF EXISTS work_order_status_history CASCADE;
DROP TABLE IF EXISTS work_order CASCADE;
DROP TABLE IF EXISTS work_order_status CASCADE;
DROP TABLE IF EXISTS work_order_type CASCADE;
DROP TABLE IF EXISTS notification CASCADE;
DROP TABLE IF EXISTS machine_telemetry CASCADE;
DROP TABLE IF EXISTS machine_event CASCADE;
DROP TABLE IF EXISTS machine_status_history CASCADE;
DROP TABLE IF EXISTS cash_collection CASCADE;
DROP TABLE IF EXISTS tmc_movement CASCADE;
DROP TABLE IF EXISTS tmc_item CASCADE;
DROP TABLE IF EXISTS tmc_category CASCADE;
DROP TABLE IF EXISTS service_record CASCADE;
DROP TABLE IF EXISTS sale CASCADE;
DROP TABLE IF EXISTS payment_method CASCADE;
DROP TABLE IF EXISTS machine_inventory CASCADE;
DROP TABLE IF EXISTS product CASCADE;
DROP TABLE IF EXISTS machine_equipment CASCADE;
DROP TABLE IF EXISTS equipment_type CASCADE;
DROP TABLE IF EXISTS news CASCADE;
DROP TABLE IF EXISTS refresh_token CASCADE;
DROP TABLE IF EXISTS engineer_skill CASCADE;
DROP TABLE IF EXISTS vending_machine CASCADE;
DROP TABLE IF EXISTS app_user CASCADE;
DROP TABLE IF EXISTS user_role CASCADE;
DROP TABLE IF EXISTS modem CASCADE;
DROP TABLE IF EXISTS provider CASCADE;
DROP TABLE IF EXISTS connection_type CASCADE;
DROP TABLE IF EXISTS machine_model CASCADE;
DROP TABLE IF EXISTS machine_status CASCADE;
DROP TABLE IF EXISTS machine_type CASCADE;
DROP TABLE IF EXISTS manufacturer CASCADE;
DROP TABLE IF EXISTS country CASCADE;
DROP TABLE IF EXISTS company CASCADE;

DROP FUNCTION IF EXISTS fn_machine_validate() CASCADE;
DROP FUNCTION IF EXISTS fn_tmc_movement_check() CASCADE;
DROP FUNCTION IF EXISTS fn_tmc_movement_apply() CASCADE;
DROP FUNCTION IF EXISTS fn_set_updated_at() CASCADE;

-- =====================================================================================
-- 1. СПРАВОЧНИКИ
-- =====================================================================================

-- Страны производства (список выбора)
CREATE TABLE country (
    country_id  smallserial PRIMARY KEY,
    name        varchar(100) NOT NULL,
    iso_code    char(2)      NOT NULL,
    CONSTRAINT uq_country_name UNIQUE (name),
    CONSTRAINT uq_country_iso  UNIQUE (iso_code)
);

-- Фирмы-изготовители
CREATE TABLE manufacturer (
    manufacturer_id serial PRIMARY KEY,
    name            varchar(150) NOT NULL,
    CONSTRAINT uq_manufacturer_name UNIQUE (name)
);

-- Типы аппаратов по виду оплаты
CREATE TABLE machine_type (
    machine_type_id smallserial PRIMARY KEY,
    name            varchar(60) NOT NULL,
    supports_cash   boolean     NOT NULL,
    supports_card   boolean     NOT NULL,
    CONSTRAINT uq_machine_type_name UNIQUE (name),
    CONSTRAINT chk_machine_type_payment CHECK (supports_cash OR supports_card)
);

-- Статусы ТА (список выбора)
CREATE TABLE machine_status (
    status_id smallserial PRIMARY KEY,
    code      varchar(30) NOT NULL,
    name      varchar(60) NOT NULL,
    color     varchar(20) NOT NULL,
    CONSTRAINT uq_machine_status_code UNIQUE (code),
    CONSTRAINT uq_machine_status_name UNIQUE (name)
);

-- Модели аппаратов. Фирма-изготовитель и страна производства зависят от модели,
-- поэтому хранятся здесь (устранение транзитивной зависимости machine -> model -> manufacturer)
CREATE TABLE machine_model (
    model_id        serial PRIMARY KEY,
    name            varchar(120) NOT NULL,
    manufacturer_id int          NOT NULL REFERENCES manufacturer (manufacturer_id),
    country_id      smallint     NOT NULL REFERENCES country (country_id),
    machine_type_id smallint     NOT NULL REFERENCES machine_type (machine_type_id),
    category        varchar(20)  NOT NULL DEFAULT 'Снеки',   -- Кофе / Снеки
    CONSTRAINT uq_model_name_manufacturer UNIQUE (name, manufacturer_id),
    CONSTRAINT chk_model_category CHECK (category IN ('Кофе', 'Снеки'))
);

-- Типы подключения (для фильтра «Тип подключения» в мониторе ТА)
CREATE TABLE connection_type (
    connection_type_id smallserial PRIMARY KEY,
    name               varchar(60) NOT NULL,
    CONSTRAINT uq_connection_type_name UNIQUE (name)
);

-- Провайдеры связи
CREATE TABLE provider (
    provider_id serial PRIMARY KEY,
    name        varchar(100) NOT NULL,
    CONSTRAINT uq_provider_name UNIQUE (name)
);

-- Модемы
CREATE TABLE modem (
    modem_id      serial PRIMARY KEY,
    imei          varchar(20)  NOT NULL,
    model         varchar(80)  NOT NULL,
    provider_id   int          NOT NULL REFERENCES provider (provider_id),
    is_active     boolean      NOT NULL DEFAULT true,
    installed_at  date         NOT NULL DEFAULT CURRENT_DATE,
    CONSTRAINT uq_modem_imei UNIQUE (imei),
    CONSTRAINT chk_modem_imei CHECK (imei ~ '^[0-9]{15}$')
);

-- =====================================================================================
-- 2. КОМПАНИИ И ПОЛЬЗОВАТЕЛИ
-- =====================================================================================

CREATE TABLE company (
    company_id serial PRIMARY KEY,
    name       varchar(200) NOT NULL,
    kind       varchar(20)  NOT NULL DEFAULT 'franchisee',
    inn        varchar(12),
    address    text,
    phone      varchar(30),
    email      varchar(150),
    is_active  boolean      NOT NULL DEFAULT true,
    created_at timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT uq_company_name UNIQUE (name),
    CONSTRAINT uq_company_inn  UNIQUE (inn),
    CONSTRAINT chk_company_kind CHECK (kind IN ('franchisor', 'franchisee'))
);

CREATE TABLE user_role (
    role_id smallserial PRIMARY KEY,
    code    varchar(30)  NOT NULL,
    name    varchar(60)  NOT NULL,
    CONSTRAINT uq_user_role_code UNIQUE (code),
    CONSTRAINT uq_user_role_name UNIQUE (name)
);

CREATE TABLE app_user (
    user_id         serial PRIMARY KEY,
    company_id      int          NOT NULL REFERENCES company (company_id),
    role_id         smallint     NOT NULL REFERENCES user_role (role_id),
    last_name       varchar(100) NOT NULL,
    first_name      varchar(100) NOT NULL,
    middle_name     varchar(100),
    email           varchar(150) NOT NULL,
    phone           varchar(30),
    employee_number varchar(30),
    password_hash   text         NOT NULL,
    photo_url       text,
    is_active       boolean      NOT NULL DEFAULT true,
    created_at      timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT uq_app_user_email   UNIQUE (email),
    CONSTRAINT uq_app_user_tabnum  UNIQUE (employee_number),
    CONSTRAINT chk_app_user_email  CHECK (email ~* '^[^@\s]+@[^@\s]+\.[^@\s]+$')
);

-- Перечень моделей, которые инженер может обслуживать (многие-ко-многим)
CREATE TABLE engineer_skill (
    user_id  int NOT NULL REFERENCES app_user (user_id) ON DELETE CASCADE,
    model_id int NOT NULL REFERENCES machine_model (model_id) ON DELETE CASCADE,
    PRIMARY KEY (user_id, model_id)
);

-- Токены обновления (JWT refresh / logout)
CREATE TABLE refresh_token (
    token_id   bigserial PRIMARY KEY,
    user_id    int          NOT NULL REFERENCES app_user (user_id) ON DELETE CASCADE,
    token      varchar(200) NOT NULL,
    issued_at  timestamptz  NOT NULL DEFAULT now(),
    expires_at timestamptz  NOT NULL,
    revoked_at timestamptz,
    CONSTRAINT uq_refresh_token UNIQUE (token)
);

-- =====================================================================================
-- 3. ВЕНДИНГОВЫЕ АППАРАТЫ
-- =====================================================================================

CREATE TABLE vending_machine (
    machine_id                  serial PRIMARY KEY,
    name                        varchar(150) NOT NULL,          -- Название автомата
    company_id                  int          NOT NULL REFERENCES company (company_id),
    model_id                    int          NOT NULL REFERENCES machine_model (model_id),
    modem_id                    int          REFERENCES modem (modem_id) ON DELETE SET NULL,
    status_id                   smallint     NOT NULL REFERENCES machine_status (status_id),
    connection_type_id          smallint     NOT NULL REFERENCES connection_type (connection_type_id),
    location_address            text         NOT NULL,          -- Адрес
    location_place              varchar(200),                   -- Место установки (ТЦ, офис...)
    serial_number               varchar(60)  NOT NULL,          -- Серийный номер
    inventory_number            varchar(60)  NOT NULL,          -- Инвентарный номер ТА
    manufacture_date            date         NOT NULL,          -- Дата изготовления
    commissioned_date           date         NOT NULL,          -- Дата ввода в эксплуатацию
    created_date                date         NOT NULL DEFAULT CURRENT_DATE, -- Дата внесения в систему
    last_verification_date      date,                            -- Дата последней поверки
    verification_interval_months smallint,                       -- Межповерочный интервал, мес.
    next_verification_date      date,                            -- Расчётная дата следующей поверки (триггер)
    resource_hours              integer,                         -- Ресурс ТА, ч
    worked_hours                integer      NOT NULL DEFAULT 0, -- Наработка, ч
    next_service_date           date,                            -- Дата следующего ремонта/обслуживания
    service_duration_hours      smallint     NOT NULL,           -- Время обслуживания, ч (1..20)
    inventory_date              date,                            -- Дата инвентаризации
    last_verified_by            int          REFERENCES app_user (user_id),
    cash_balance                numeric(12,2) NOT NULL DEFAULT 0, -- Деньги на счету
    notes                       text,
    is_deleted                  boolean      NOT NULL DEFAULT false,

    CONSTRAINT chk_machine_serial_format  CHECK (btrim(serial_number) <> ''),
    CONSTRAINT chk_machine_inventory_fmt  CHECK (btrim(inventory_number) <> ''),
    -- Дата ввода в эксплуатацию: не раньше даты изготовления и не позже даты внесения в систему
    CONSTRAINT chk_machine_commissioned   CHECK (commissioned_date BETWEEN manufacture_date AND created_date),
    -- Ресурс ТА - положительное число
    CONSTRAINT chk_machine_resource       CHECK (resource_hours IS NULL OR resource_hours > 0),
    CONSTRAINT chk_machine_worked         CHECK (worked_hours >= 0),
    CONSTRAINT chk_machine_worked_limit   CHECK (resource_hours IS NULL OR worked_hours <= resource_hours),
    -- Межповерочный интервал - положительное число месяцев
    CONSTRAINT chk_machine_interval       CHECK (verification_interval_months IS NULL OR verification_interval_months > 0),
    -- Дата следующего ремонта/обслуживания - позже даты внесения ТА в систему
    CONSTRAINT chk_machine_next_service   CHECK (next_service_date IS NULL OR next_service_date > created_date),
    -- Время обслуживания: от 1 до 20 часов
    CONSTRAINT chk_machine_service_hours  CHECK (service_duration_hours BETWEEN 1 AND 20),
    CONSTRAINT chk_machine_cash           CHECK (cash_balance >= 0),
    CONSTRAINT chk_machine_interval_need  CHECK (verification_interval_months IS NULL OR last_verification_date IS NOT NULL)
);

-- Уникальность серийного и инвентарного номеров (среди не удалённых ТА)
CREATE UNIQUE INDEX uq_machine_serial    ON vending_machine (serial_number)    WHERE NOT is_deleted;
CREATE UNIQUE INDEX uq_machine_inventory ON vending_machine (inventory_number) WHERE NOT is_deleted;
-- Один модем - один аппарат
CREATE UNIQUE INDEX uq_machine_modem     ON vending_machine (modem_id)         WHERE modem_id IS NOT NULL AND NOT is_deleted;

CREATE INDEX ix_machine_company ON vending_machine (company_id);
CREATE INDEX ix_machine_status  ON vending_machine (status_id);
CREATE INDEX ix_machine_model   ON vending_machine (model_id);

-- Оборудование конкретного ТА (для монитора: выделение зелёным)
CREATE TABLE equipment_type (
    equipment_type_id smallserial PRIMARY KEY,
    name              varchar(100) NOT NULL,
    CONSTRAINT uq_equipment_type_name UNIQUE (name)
);

CREATE TABLE machine_equipment (
    machine_id        int      NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    equipment_type_id smallint NOT NULL REFERENCES equipment_type (equipment_type_id),
    serial_number     varchar(60),
    is_ok             boolean  NOT NULL DEFAULT true,
    installed_at      date     NOT NULL DEFAULT CURRENT_DATE,
    PRIMARY KEY (machine_id, equipment_type_id)
);

-- =====================================================================================
-- 4. ТОВАРЫ, ЗАПАСЫ, ПРОДАЖИ
-- =====================================================================================

CREATE TABLE product (
    product_id  serial PRIMARY KEY,
    name        varchar(150)   NOT NULL,
    description text,
    price       numeric(10,2)  NOT NULL,
    category    varchar(60),
    is_active   boolean        NOT NULL DEFAULT true,
    CONSTRAINT uq_product_name UNIQUE (name),
    CONSTRAINT chk_product_price CHECK (price > 0)
);

-- Количество в наличии и минимальный запас зависят от пары «аппарат - товар»
CREATE TABLE machine_inventory (
    machine_id   int           NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    product_id   int           NOT NULL REFERENCES product (product_id),
    slot_code    varchar(10),
    quantity     int           NOT NULL DEFAULT 0,
    min_quantity int           NOT NULL DEFAULT 5,
    PRIMARY KEY (machine_id, product_id),
    CONSTRAINT chk_inventory_quantity CHECK (quantity >= 0),
    CONSTRAINT chk_inventory_min      CHECK (min_quantity >= 0)
);

CREATE TABLE payment_method (
    payment_method_id smallserial PRIMARY KEY,
    code              varchar(20) NOT NULL,
    name              varchar(40) NOT NULL,
    CONSTRAINT uq_payment_method_code UNIQUE (code),
    CONSTRAINT uq_payment_method_name UNIQUE (name)
);

CREATE TABLE sale (
    sale_id          bigserial PRIMARY KEY,
    machine_id       int           NOT NULL REFERENCES vending_machine (machine_id),
    product_id       int           NOT NULL REFERENCES product (product_id),
    quantity         int           NOT NULL,
    unit_price       numeric(10,2) NOT NULL,   -- цена на момент продажи (историчность)
    amount           numeric(12,2) NOT NULL,   -- сумма продажи
    sale_at          timestamptz   NOT NULL,
    payment_method_id smallint     NOT NULL REFERENCES payment_method (payment_method_id),
    CONSTRAINT chk_sale_quantity CHECK (quantity > 0),
    CONSTRAINT chk_sale_price    CHECK (unit_price > 0),
    CONSTRAINT chk_sale_amount   CHECK (amount = quantity * unit_price)
);

CREATE INDEX ix_sale_machine_date ON sale (machine_id, sale_at DESC);
CREATE INDEX ix_sale_product      ON sale (product_id);
CREATE INDEX ix_sale_date         ON sale (sale_at DESC);

-- =====================================================================================
-- 5. ОБСЛУЖИВАНИЕ, СОБЫТИЯ, ИНКАССАЦИЯ, ИСТОРИЯ СТАТУСОВ
-- =====================================================================================

CREATE TABLE service_record (
    service_id       serial PRIMARY KEY,
    machine_id       int         NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    service_date     date        NOT NULL,
    work_description text        NOT NULL,     -- Описание работы
    problems         text,                     -- Выявленные проблемы
    performer_id     int         NOT NULL REFERENCES app_user (user_id),
    created_at       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_service_date CHECK (service_date <= CURRENT_DATE)
);

CREATE INDEX ix_service_machine ON service_record (machine_id, service_date DESC);

CREATE TABLE machine_event (
    event_id    bigserial PRIMARY KEY,
    machine_id  int         NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    level       varchar(10) NOT NULL,           -- critical / warning / info
    code        varchar(40) NOT NULL,
    message     text        NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now(),
    is_resolved boolean     NOT NULL DEFAULT false,
    CONSTRAINT chk_event_level CHECK (level IN ('critical', 'warning', 'info'))
);

CREATE INDEX ix_event_machine ON machine_event (machine_id, created_at DESC);

CREATE TABLE machine_status_history (
    history_id    bigserial PRIMARY KEY,
    machine_id    int         NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    old_status_id smallint    REFERENCES machine_status (status_id),
    new_status_id smallint    NOT NULL REFERENCES machine_status (status_id),
    changed_at    timestamptz NOT NULL DEFAULT now(),
    changed_by    int         REFERENCES app_user (user_id),
    reason        text
);

CREATE INDEX ix_status_history_machine ON machine_status_history (machine_id, changed_at DESC);

CREATE TABLE cash_collection (
    collection_id serial PRIMARY KEY,
    machine_id    int           NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    amount        numeric(12,2) NOT NULL,
    collected_at  timestamptz   NOT NULL DEFAULT now(),
    user_id       int           REFERENCES app_user (user_id),
    note          text,
    CONSTRAINT chk_collection_amount CHECK (amount > 0)
);

-- Телеметрия (снимки состояния, которые генерирует API-эмулятор)
CREATE TABLE machine_telemetry (
    telemetry_id bigserial PRIMARY KEY,
    machine_id   int           NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    captured_at  timestamptz   NOT NULL DEFAULT now(),
    is_online    boolean       NOT NULL,
    signal_level smallint,
    cash_amount  numeric(12,2) NOT NULL,
    loading      jsonb         NOT NULL DEFAULT '{}'::jsonb,
    statuses     jsonb         NOT NULL DEFAULT '[]'::jsonb,
    CONSTRAINT chk_telemetry_signal CHECK (signal_level IS NULL OR signal_level BETWEEN 0 AND 100),
    CONSTRAINT chk_telemetry_cash   CHECK (cash_amount >= 0)
);

CREATE INDEX ix_telemetry_machine ON machine_telemetry (machine_id, captured_at DESC);

-- Push-уведомления (журнал + отправка на сервер)
CREATE TABLE notification (
    notification_id bigserial PRIMARY KEY,
    machine_id      int         REFERENCES vending_machine (machine_id) ON DELETE SET NULL,
    user_id         int         REFERENCES app_user (user_id) ON DELETE SET NULL,
    level           varchar(10) NOT NULL,       -- critical / warning / info
    title           varchar(150) NOT NULL,
    message         varchar(300) NOT NULL,
    source          varchar(30) NOT NULL DEFAULT 'server',
    is_read         boolean     NOT NULL DEFAULT false,
    created_at      timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_notification_level CHECK (level IN ('critical', 'warning', 'info'))
);

CREATE INDEX ix_notification_created ON notification (created_at DESC);

-- =====================================================================================
-- 6. УЧЁТ ТМЦ
-- =====================================================================================

CREATE TABLE tmc_category (
    category_id serial PRIMARY KEY,
    name        varchar(100) NOT NULL,
    CONSTRAINT uq_tmc_category_name UNIQUE (name)
);

CREATE TABLE tmc_item (
    item_id      serial PRIMARY KEY,
    category_id  int           NOT NULL REFERENCES tmc_category (category_id),
    name         varchar(150)  NOT NULL,
    unit         varchar(20)   NOT NULL,
    quantity     numeric(12,2) NOT NULL DEFAULT 0,
    min_quantity numeric(12,2) NOT NULL DEFAULT 0,
    price        numeric(12,2) NOT NULL DEFAULT 0,
    CONSTRAINT uq_tmc_item_name UNIQUE (name),
    CONSTRAINT chk_tmc_quantity CHECK (quantity >= 0),
    CONSTRAINT chk_tmc_min      CHECK (min_quantity >= 0),
    CONSTRAINT chk_tmc_price    CHECK (price >= 0)
);

CREATE TABLE tmc_movement (
    movement_id   serial PRIMARY KEY,
    item_id       int           NOT NULL REFERENCES tmc_item (item_id),
    machine_id    int           REFERENCES vending_machine (machine_id) ON DELETE SET NULL,
    movement_type varchar(12)   NOT NULL,       -- in / out / writeoff
    quantity      numeric(12,2) NOT NULL,
    moved_at      timestamptz   NOT NULL DEFAULT now(),
    user_id       int           REFERENCES app_user (user_id),
    comment       text,
    CONSTRAINT chk_tmc_movement_type CHECK (movement_type IN ('in', 'out', 'writeoff')),
    CONSTRAINT chk_tmc_movement_qty  CHECK (quantity > 0)
);

-- =====================================================================================
-- 7. НОВОСТИ
-- =====================================================================================

CREATE TABLE news (
    news_id      serial PRIMARY KEY,
    title        varchar(200) NOT NULL,
    body         text         NOT NULL,
    published_at timestamptz  NOT NULL DEFAULT now(),
    is_active    boolean      NOT NULL DEFAULT true,
    author_id    int          REFERENCES app_user (user_id)
);

-- =====================================================================================
-- 8. ЗАЯВКИ НА ОБСЛУЖИВАНИЕ (модуль «График работ»), ПРОТОКОЛЫ, ЗАМЕТКИ
-- =====================================================================================

CREATE TABLE work_order_type (
    type_id smallserial PRIMARY KEY,
    code    varchar(20)  NOT NULL,
    name    varchar(80)  NOT NULL,
    CONSTRAINT uq_work_order_type_code UNIQUE (code),
    CONSTRAINT uq_work_order_type_name UNIQUE (name)
);

CREATE TABLE work_order_status (
    status_id smallserial PRIMARY KEY,
    code      varchar(20) NOT NULL,
    name      varchar(40) NOT NULL,
    CONSTRAINT uq_work_order_status_code UNIQUE (code),
    CONSTRAINT uq_work_order_status_name UNIQUE (name)
);

CREATE TABLE work_order (
    work_order_id  serial PRIMARY KEY,
    number         varchar(30)   NOT NULL,
    machine_id     int           NOT NULL REFERENCES vending_machine (machine_id) ON DELETE CASCADE,
    type_id        smallint      NOT NULL REFERENCES work_order_type (type_id),
    status_id      smallint      NOT NULL REFERENCES work_order_status (status_id),
    priority       smallint      NOT NULL DEFAULT 3,   -- 1 - наивысший
    scheduled_date date          NOT NULL,
    start_hour     smallint      NOT NULL DEFAULT 9,
    duration_hours numeric(4,1)  NOT NULL,             -- время на обслуживание ТА
    travel_hours   numeric(4,1)  NOT NULL DEFAULT 2,   -- 1 ч до точки + 1 ч от точки
    engineer_id    int           REFERENCES app_user (user_id),
    description    text,
    reject_reason  text,
    created_at     timestamptz   NOT NULL DEFAULT now(),
    closed_at      timestamptz,
    CONSTRAINT uq_work_order_number   UNIQUE (number),
    CONSTRAINT chk_work_order_priority CHECK (priority BETWEEN 1 AND 5),
    CONSTRAINT chk_work_order_start   CHECK (start_hour BETWEEN 0 AND 23),
    CONSTRAINT chk_work_order_duration CHECK (duration_hours > 0 AND duration_hours <= 20),
    CONSTRAINT chk_work_order_travel   CHECK (travel_hours >= 0)
);

CREATE INDEX ix_work_order_date ON work_order (scheduled_date, engineer_id);
CREATE INDEX ix_work_order_machine ON work_order (machine_id);

CREATE TABLE work_order_status_history (
    history_id     bigserial PRIMARY KEY,
    work_order_id  int         NOT NULL REFERENCES work_order (work_order_id) ON DELETE CASCADE,
    old_status_id  smallint    REFERENCES work_order_status (status_id),
    new_status_id  smallint    NOT NULL REFERENCES work_order_status (status_id),
    changed_at     timestamptz NOT NULL DEFAULT now(),
    changed_by     int         REFERENCES app_user (user_id),
    comment        text
);

-- Протокол осмотра (мобильное приложение инженера)
CREATE TABLE inspection_protocol (
    protocol_id     serial PRIMARY KEY,
    work_order_id   int          NOT NULL REFERENCES work_order (work_order_id) ON DELETE CASCADE,
    machine_id      int          NOT NULL REFERENCES vending_machine (machine_id),
    engineer_id     int          NOT NULL REFERENCES app_user (user_id),
    protocol_type   varchar(20)  NOT NULL,     -- planned / emergency
    inspected_at    timestamptz  NOT NULL,
    location_name   text         NOT NULL,
    model_name      varchar(150) NOT NULL,
    engineer_name   varchar(300) NOT NULL,
    checklist       jsonb        NOT NULL,     -- заполненный чек-лист
    counter_value   integer,                   -- показания счётчика (0..65000)
    photos          jsonb        NOT NULL DEFAULT '[]'::jsonb,
    client_signature text,
    created_at      timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT uq_protocol_work_order UNIQUE (work_order_id),
    CONSTRAINT chk_protocol_type CHECK (protocol_type IN ('planned', 'emergency')),
    CONSTRAINT chk_protocol_counter CHECK (counter_value IS NULL OR counter_value BETWEEN 0 AND 65000)
);

-- Заметки инженера (синхронизируются с сервером)
CREATE TABLE note (
    note_id    serial PRIMARY KEY,
    user_id    int         NOT NULL REFERENCES app_user (user_id) ON DELETE CASCADE,
    title      varchar(200) NOT NULL,
    body       text        NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE note_attachment (
    attachment_id serial PRIMARY KEY,
    note_id       int         NOT NULL REFERENCES note (note_id) ON DELETE CASCADE,
    kind          varchar(10) NOT NULL,        -- photo / video
    file_name     varchar(255) NOT NULL,
    content       text        NOT NULL,        -- base64 или ссылка
    created_at    timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT chk_attachment_kind CHECK (kind IN ('photo', 'video'))
);

-- =====================================================================================
-- 9. ТРИГГЕРЫ (ограничения, которые нельзя выразить через CHECK)
-- =====================================================================================

-- 9.1. Проверка дат относительно текущей даты, расчёт даты следующей поверки,
--      понятные сообщения при дублировании серийного/инвентарного номеров.
CREATE OR REPLACE FUNCTION fn_machine_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    -- Дата внесения ТА в систему не изменяется
    IF TG_OP = 'UPDATE' AND NEW.created_date <> OLD.created_date THEN
        RAISE EXCEPTION 'Дата внесения ТА в систему не может быть изменена'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_machine_created_date';
    END IF;

    -- Серийный номер
    IF EXISTS (SELECT 1 FROM vending_machine
               WHERE serial_number = NEW.serial_number
                 AND machine_id <> NEW.machine_id
                 AND NOT is_deleted) THEN
        RAISE EXCEPTION 'ТА с таким серийным номером уже существует'
            USING ERRCODE = 'unique_violation', CONSTRAINT = 'uq_machine_serial';
    END IF;

    -- Инвентарный номер
    IF EXISTS (SELECT 1 FROM vending_machine
               WHERE inventory_number = NEW.inventory_number
                 AND machine_id <> NEW.machine_id
                 AND NOT is_deleted) THEN
        RAISE EXCEPTION 'ТА с таким инвентарным номером уже существует'
            USING ERRCODE = 'unique_violation', CONSTRAINT = 'uq_machine_inventory';
    END IF;

    -- Дата последней поверки: не раньше даты изготовления и не позже текущей даты
    IF NEW.last_verification_date IS NOT NULL THEN
        IF NEW.last_verification_date < NEW.manufacture_date THEN
            RAISE EXCEPTION 'Дата последней поверки не может быть раньше даты изготовления (%)',
                to_char(NEW.manufacture_date, 'DD.MM.YYYY')
                USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_machine_verification_date';
        END IF;
        IF NEW.last_verification_date > CURRENT_DATE THEN
            RAISE EXCEPTION 'Дата последней поверки не может быть позже текущей даты (%)',
                to_char(CURRENT_DATE, 'DD.MM.YYYY')
                USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_machine_verification_date';
        END IF;
    END IF;

    -- Дата инвентаризации: не раньше даты изготовления и не позже текущей даты
    IF NEW.inventory_date IS NOT NULL THEN
        IF NEW.inventory_date < NEW.manufacture_date THEN
            RAISE EXCEPTION 'Дата инвентаризации не может быть раньше даты изготовления (%)',
                to_char(NEW.manufacture_date, 'DD.MM.YYYY')
                USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_machine_inventory_date';
        END IF;
        IF NEW.inventory_date > CURRENT_DATE THEN
            RAISE EXCEPTION 'Дата инвентаризации не может быть позже текущей даты (%)',
                to_char(CURRENT_DATE, 'DD.MM.YYYY')
                USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_machine_inventory_date';
        END IF;
    END IF;

    -- Расчёт ожидаемой даты следующей поверки = дата последней поверки + межповерочный интервал
    IF NEW.last_verification_date IS NOT NULL AND NEW.verification_interval_months IS NOT NULL THEN
        NEW.next_verification_date :=
            (NEW.last_verification_date + make_interval(months => NEW.verification_interval_months))::date;
    ELSE
        NEW.next_verification_date := NULL;
    END IF;

    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_machine_validate
BEFORE INSERT OR UPDATE ON vending_machine
FOR EACH ROW EXECUTE FUNCTION fn_machine_validate();

-- 9.2. Движение ТМЦ: проверка достаточности остатка (BEFORE) и изменение остатка (AFTER)
CREATE OR REPLACE FUNCTION fn_tmc_movement_check() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_qty numeric(12,2);
BEGIN
    IF NEW.movement_type IN ('out', 'writeoff') THEN
        SELECT quantity INTO v_qty FROM tmc_item WHERE item_id = NEW.item_id;
        IF NOT FOUND THEN
            RAISE EXCEPTION 'ТМЦ с идентификатором % не найдено', NEW.item_id;
        END IF;
        IF v_qty < NEW.quantity THEN
            RAISE EXCEPTION 'Недостаточно ТМЦ на складе для списания: запрошено %, в наличии %',
                trim_scale(NEW.quantity), trim_scale(v_qty)
                USING ERRCODE = 'check_violation', CONSTRAINT = 'chk_tmc_movement_balance';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_tmc_movement_check
BEFORE INSERT ON tmc_movement
FOR EACH ROW EXECUTE FUNCTION fn_tmc_movement_check();

CREATE OR REPLACE FUNCTION fn_tmc_movement_apply() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_delta numeric(12,2);
BEGIN
    IF TG_OP = 'INSERT' THEN
        v_delta := CASE WHEN NEW.movement_type = 'in' THEN NEW.quantity ELSE -NEW.quantity END;
        UPDATE tmc_item SET quantity = quantity + v_delta WHERE item_id = NEW.item_id;
        IF NOT FOUND THEN
            RAISE EXCEPTION 'ТМЦ с идентификатором % не найдено', NEW.item_id;
        END IF;
        IF (SELECT quantity FROM tmc_item WHERE item_id = NEW.item_id) < 0 THEN
            RAISE EXCEPTION 'Недостаточно ТМЦ на складе для списания'
                USING ERRCODE = 'check_violation';
        END IF;
    ELSIF TG_OP = 'DELETE' THEN
        v_delta := CASE WHEN OLD.movement_type = 'in' THEN -OLD.quantity ELSE OLD.quantity END;
        UPDATE tmc_item SET quantity = quantity + v_delta WHERE item_id = OLD.item_id;
    END IF;
    RETURN NULL;
END;
$$;

CREATE TRIGGER trg_tmc_movement_apply
AFTER INSERT OR DELETE ON tmc_movement
FOR EACH ROW EXECUTE FUNCTION fn_tmc_movement_apply();

-- 9.3. Автообновление updated_at
CREATE OR REPLACE FUNCTION fn_set_updated_at() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.updated_at := now();
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_note_updated_at
BEFORE UPDATE ON note
FOR EACH ROW EXECUTE FUNCTION fn_set_updated_at();

-- =====================================================================================
-- 10. ПРЕДСТАВЛЕНИЯ
-- =====================================================================================

-- 10.1. Полная карточка ТА (в т.ч. совокупный доход за всё время)
CREATE OR REPLACE VIEW v_machine_details AS
SELECT
    m.machine_id,
    m.name,
    m.company_id,
    c.name                       AS company_name,
    m.model_id,
    md.name                      AS model_name,
    mf.name                      AS manufacturer_name,
    cn.name                      AS country_name,
    mt.name                      AS machine_type_name,
    mt.supports_cash,
    mt.supports_card,
    m.status_id,
    st.code                      AS status_code,
    st.name                      AS status_name,
    st.color                     AS status_color,
    m.modem_id,
    mo.imei                      AS modem_imei,
    mo.model                     AS modem_model,
    p.name                       AS provider_name,
    m.connection_type_id,
    ct.name                      AS connection_type_name,
    m.location_address,
    m.location_place,
    m.serial_number,
    m.inventory_number,
    m.manufacture_date,
    m.commissioned_date,
    m.created_date,
    m.last_verification_date,
    m.verification_interval_months,
    m.next_verification_date,
    m.resource_hours,
    m.worked_hours,
    CASE WHEN m.resource_hours IS NULL OR m.resource_hours = 0 THEN NULL
         ELSE round(m.worked_hours * 100.0 / m.resource_hours, 1) END AS resource_used_percent,
    m.next_service_date,
    m.service_duration_hours,
    m.inventory_date,
    m.last_verified_by,
    u.last_name || ' ' || u.first_name || COALESCE(' ' || u.middle_name, '') AS last_verified_by_name,
    m.cash_balance,
    m.notes,
    COALESCE(s.total_revenue, 0)::numeric(14,2) AS total_revenue,
    COALESCE(s.sales_count, 0)                 AS sales_count,
    s.last_sale_at,
    (m.next_verification_date IS NOT NULL AND m.next_verification_date < CURRENT_DATE) AS verification_overdue
FROM vending_machine m
JOIN company c        ON c.company_id = m.company_id
JOIN machine_model md ON md.model_id = m.model_id
JOIN manufacturer mf  ON mf.manufacturer_id = md.manufacturer_id
JOIN country cn       ON cn.country_id = md.country_id
JOIN machine_type mt  ON mt.machine_type_id = md.machine_type_id
JOIN machine_status st ON st.status_id = m.status_id
JOIN connection_type ct ON ct.connection_type_id = m.connection_type_id
LEFT JOIN modem mo    ON mo.modem_id = m.modem_id
LEFT JOIN provider p  ON p.provider_id = mo.provider_id
LEFT JOIN app_user u  ON u.user_id = m.last_verified_by
LEFT JOIN (
    SELECT machine_id, SUM(amount) AS total_revenue, COUNT(*) AS sales_count, MAX(sale_at) AS last_sale_at
    FROM sale GROUP BY machine_id
) s ON s.machine_id = m.machine_id
WHERE NOT m.is_deleted;

-- 10.2. Склонность товаров к продажам (средние продажи в день за последние 30 дней)
CREATE OR REPLACE VIEW v_product_sales_propensity AS
SELECT
    p.product_id,
    p.name,
    p.category,
    p.price,
    COALESCE(SUM(s.quantity), 0)                                       AS sold_last_30_days,
    COALESCE(SUM(s.amount), 0)::numeric(14,2)                          AS revenue_last_30_days,
    round(COALESCE(SUM(s.quantity), 0) / 30.0, 2)                      AS avg_daily_sales,
    CASE
        WHEN COALESCE(SUM(s.quantity), 0) / 30.0 >= 5 THEN 'Высокая'
        WHEN COALESCE(SUM(s.quantity), 0) / 30.0 >= 2 THEN 'Средняя'
        ELSE 'Низкая'
    END                                                                AS sales_propensity
FROM product p
LEFT JOIN sale s ON s.product_id = p.product_id AND s.sale_at >= CURRENT_DATE - INTERVAL '30 days'
GROUP BY p.product_id, p.name, p.category, p.price;

-- 10.3. Запасы с признаком необходимости пополнения
CREATE OR REPLACE VIEW v_machine_inventory_status AS
SELECT
    i.machine_id,
    m.name AS machine_name,
    i.product_id,
    p.name AS product_name,
    i.slot_code,
    i.quantity,
    i.min_quantity,
    (i.quantity <= i.min_quantity) AS needs_restock
FROM machine_inventory i
JOIN product p ON p.product_id = i.product_id
JOIN vending_machine m ON m.machine_id = i.machine_id
WHERE NOT m.is_deleted;

-- 10.4. План технического обслуживания (для календаря)
CREATE OR REPLACE VIEW v_machine_maintenance AS
SELECT
    m.machine_id,
    m.name                AS machine_name,
    md.name               AS model_name,
    m.location_address,
    c.name                AS company_name,
    m.next_verification_date AS planned_date,
    'verification'        AS reason,
    CASE
        WHEN m.next_verification_date < CURRENT_DATE THEN 'overdue'
        WHEN m.next_verification_date <= CURRENT_DATE + 5 THEN 'soon'
        ELSE 'planned'
    END AS state
FROM vending_machine m
JOIN machine_model md ON md.model_id = m.model_id
JOIN company c ON c.company_id = m.company_id
WHERE NOT m.is_deleted AND m.next_verification_date IS NOT NULL
UNION ALL
SELECT
    m.machine_id,
    m.name,
    md.name,
    m.location_address,
    c.name,
    m.next_service_date,
    'service',
    CASE
        WHEN m.next_service_date < CURRENT_DATE THEN 'overdue'
        WHEN m.next_service_date <= CURRENT_DATE + 5 THEN 'soon'
        ELSE 'planned'
    END
FROM vending_machine m
JOIN machine_model md ON md.model_id = m.model_id
JOIN company c ON c.company_id = m.company_id
WHERE NOT m.is_deleted AND m.next_service_date IS NOT NULL
UNION ALL
SELECT
    m.machine_id,
    m.name,
    md.name,
    m.location_address,
    c.name,
    CURRENT_DATE,
    'resource',
    'overdue'
FROM vending_machine m
JOIN machine_model md ON md.model_id = m.model_id
JOIN company c ON c.company_id = m.company_id
WHERE NOT m.is_deleted
  AND m.resource_hours IS NOT NULL
  AND m.worked_hours * 100.0 / m.resource_hours >= 80;

-- =====================================================================================
-- 11. НАЧАЛЬНЫЕ ТЕСТОВЫЕ ДАННЫЕ
-- =====================================================================================

INSERT INTO country (name, iso_code) VALUES
    ('Россия', 'RU'), ('Италия', 'IT'), ('Германия', 'DE'), ('США', 'US'),
    ('Испания', 'ES'), ('Южная Корея', 'KR'), ('Китай', 'CN'), ('Нидерланды', 'NL');

INSERT INTO manufacturer (name) VALUES
    ('ООО «ВендТех»'), ('Unicum'), ('Necta'), ('Crane Merchandising Systems'),
    ('Jofemar'), ('Sielaff'), ('Bianchi Vending');

INSERT INTO machine_type (name, supports_cash, supports_card) VALUES
    ('С оплатой картой', false, true),
    ('С оплатой наличными', true, false),
    ('Два вида оплаты', true, true);

INSERT INTO machine_status (code, name, color) VALUES
    ('working', 'Работает', '#2E7D32'),
    ('broken',  'Вышел из строя', '#C62828'),
    ('service', 'В ремонте/на обслуживании', '#1565C0');

INSERT INTO connection_type (name) VALUES
    ('GSM-модем'), ('Ethernet'), ('Wi-Fi'), ('Нет подключения');

INSERT INTO provider (name) VALUES ('МТС'), ('МегаФон'), ('Билайн'), ('Tele2');

INSERT INTO machine_model (name, manufacturer_id, country_id, machine_type_id, category) VALUES
    ('Foodbox 2',      2, 1, 3, 'Снеки'),
    ('Rosso',          2, 1, 2, 'Снеки'),
    ('Concerto',       3, 2, 3, 'Снеки'),
    ('Snakky',         3, 2, 1, 'Снеки'),
    ('BevMax 4',       4, 4, 1, 'Кофе'),
    ('Vision',         5, 5, 3, 'Снеки'),
    ('Robimat 75',     6, 3, 2, 'Снеки'),
    ('Aria 60',        7, 2, 1, 'Снеки'),
    ('ВендТех КФ-300', 1, 1, 3, 'Кофе');

INSERT INTO company (company_id, name, kind, inn, address, phone, email) VALUES
    (1, 'ООО «ВендСеть» (франчайзер)', 'franchisor', '7701000001', 'г. Москва, Пресненская наб., д. 12', '+7 (495) 000-00-01', 'office@vendset.ru'),
    (2, 'ООО «Торговый Дом Венд»',      'franchisee', '7702000002', 'г. Москва, ул. Ленина, д. 10',        '+7 (495) 000-00-02', 'info@tdvend.ru'),
    (3, 'ИП Смирнов А.В.',              'franchisee', '500300000003', 'г. Химки, ул. Молодёжная, д. 7',     '+7 (495) 000-00-03', 'smirnov@ip-vend.ru'),
    (4, 'ООО «Кофе-Мастер»',            'franchisee', '7804000004', 'г. Санкт-Петербург, Невский пр., д. 28', '+7 (812) 000-00-04', 'hello@coffeemaster.ru'),
    (5, 'ООО «Снек-Логистик»',          'franchisee', '7605000005', 'г. Ярославль, ул. Свободы, д. 3',    '+7 (485) 000-00-05', 'log@sneklog.ru');
SELECT setval('company_company_id_seq', (SELECT max(company_id) FROM company));

INSERT INTO user_role (code, name) VALUES
    ('admin',    'Администратор'),
    ('operator', 'Оператор'),
    ('engineer', 'Выездной инженер'),
    ('manager',  'Управляющий франчайзи');

-- Пароль для всех тестовых пользователей: Password123!
-- (BCrypt-хеш, cost = 10)
INSERT INTO app_user (user_id, company_id, role_id, last_name, first_name, middle_name, email, phone, employee_number, password_hash, photo_url) VALUES
    (1, 1, 1, 'Петров',   'Иван',    'Сергеевич',   'admin@vendset.ru',      '+7 (900) 100-00-01', 'ТА-0001', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user1.png'),
    (2, 1, 2, 'Соколова', 'Анна',    'Викторовна',  'operator@vendset.ru',   '+7 (900) 100-00-02', 'ТА-0002', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user2.png'),
    (3, 1, 3, 'Кузнецов', 'Алексей', 'Петрович',    'engineer1@vendset.ru',  '+7 (900) 100-00-03', 'ТА-0003', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user3.png'),
    (4, 1, 3, 'Морозов',  'Дмитрий', 'Олегович',    'engineer2@vendset.ru',  '+7 (900) 100-00-04', 'ТА-0004', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user4.png'),
    (5, 1, 3, 'Волков',   'Сергей',  'Игоревич',    'engineer3@vendset.ru',  '+7 (900) 100-00-05', 'ТА-0005', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user5.png'),
    (6, 2, 4, 'Смирнов',  'Андрей',  'Владимирович','smirnov@tdvend.ru',     '+7 (900) 100-00-06', 'ТА-0006', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user6.png'),
    (7, 4, 4, 'Ковалёва', 'Елена',   'Сергеевна',   'kovaleva@coffeemaster.ru', '+7 (900) 100-00-07', 'ТА-0007', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user7.png'),
    (8, 1, 3, 'Лебедев',  'Артём',   'Андреевич',   'engineer4@vendset.ru',  '+7 (900) 100-00-08', 'ТА-0008', '$2a$10$5fy8MJpvzO4mCJOTaFqpa.4uMhWObCdqJ.5dfS/ZbgKychQkwxmHa', '/avatars/user8.png');
SELECT setval('app_user_user_id_seq', (SELECT max(user_id) FROM app_user));

-- Навыки инженеров (какие модели они обслуживают)
INSERT INTO engineer_skill (user_id, model_id) VALUES
    (3, 1), (3, 2), (3, 3), (3, 9),
    (4, 3), (4, 4), (4, 5), (4, 8),
    (5, 1), (5, 6), (5, 7), (5, 9),
    (8, 2), (8, 4), (8, 5), (8, 6), (8, 7), (8, 8);

INSERT INTO modem (modem_id, imei, model, provider_id, installed_at) VALUES
    (1, '861234050000001', 'SIM800C',  1, CURRENT_DATE - 700),
    (2, '861234050000002', 'SIM800C',  2, CURRENT_DATE - 640),
    (3, '861234050000003', 'Quectel M26', 3, CURRENT_DATE - 600),
    (4, '861234050000004', 'Quectel M26', 1, CURRENT_DATE - 520),
    (5, '861234050000005', 'SIM7600E', 4, CURRENT_DATE - 400),
    (6, '861234050000006', 'SIM7600E', 2, CURRENT_DATE - 300),
    (7, '861234050000007', 'SIM800C',  1, CURRENT_DATE - 100),
    (8, '861234050000008', 'SIM7600E', 3, CURRENT_DATE - 30),
    (9, '861234050000009', 'SIM800C',  2, CURRENT_DATE - 20),
    (10, '861234050000010', 'Quectel M26', 4, CURRENT_DATE - 5);
SELECT setval('modem_modem_id_seq', (SELECT max(modem_id) FROM modem));

-- Торговые автоматы (12 шт.)
-- Даты заданы относительно текущей даты, чтобы демонстрационные данные всегда были актуальными.
INSERT INTO vending_machine (
    machine_id, name, company_id, model_id, modem_id, status_id, connection_type_id,
    location_address, location_place, serial_number, inventory_number,
    manufacture_date, commissioned_date, created_date,
    last_verification_date, verification_interval_months,
    resource_hours, worked_hours, next_service_date, service_duration_hours,
    inventory_date, last_verified_by, cash_balance, notes) VALUES
(1,  'ТА-001 БЦ «Омега»',        2, 1, 1, 1, 1, 'г. Москва, ул. Ленина, д. 10',          'БЦ «Омега», холл 1 этажа',      'UVF-2023-00011', 'ТА-00001',
     CURRENT_DATE - 900, CURRENT_DATE - 880, CURRENT_DATE - 870,
     (CURRENT_DATE - 20) - INTERVAL '6 months', 6, 20000, 17600, CURRENT_DATE + 20, 2, CURRENT_DATE - 20, 3, 18450.00, 'Высокий трафик в обеденное время'),
(2,  'ТА-002 ТЦ «Европейский»',  2, 3, 2, 1, 1, 'г. Москва, пл. Киевского Вокзала, д. 2', 'ТЦ «Европейский», 2 этаж, фудкорт', 'NCT-2022-00412', 'ТА-00002',
     CURRENT_DATE - 1200, CURRENT_DATE - 1180, CURRENT_DATE - 1170,
     (CURRENT_DATE + 3) - INTERVAL '12 months', 12, 30000, 12400, CURRENT_DATE + 45, 3, CURRENT_DATE - 35, 3, 12780.50, NULL),
(3,  'ТА-003 Бизнес-парк «Сколково»', 3, 5, 3, 1, 1, 'г. Москва, Большой б-р, д. 42',     'Бизнес-парк, корпус B, холл',   'CRN-2023-00771', 'ТА-00003',
     CURRENT_DATE - 800, CURRENT_DATE - 790, CURRENT_DATE - 780,
     (CURRENT_DATE + 40) - INTERVAL '6 months', 6, 25000, 9800, CURRENT_DATE + 40, 2, CURRENT_DATE - 12, 4, 9320.00, NULL),
(4,  'ТА-004 Вокзал «Химки»',    3, 6, NULL, 2, 4, 'г. Химки, ул. Железнодорожная, д. 1',  'Зал ожидания',                  'JFM-2021-00315', 'ТА-00004',
     CURRENT_DATE - 1500, CURRENT_DATE - 1480, CURRENT_DATE - 1470,
     (CURRENT_DATE - 45) - INTERVAL '12 months', 12, 18000, 17900, CURRENT_DATE + 5, 4, CURRENT_DATE - 60, 4, 2100.00, 'Замятие товара, нет связи'),
(5,  'ТА-005 Невский, 28',       4, 9, 4, 1, 1, 'г. Санкт-Петербург, Невский пр., д. 28', 'Кофейня, входная зона',        'VTK-2024-00102', 'ТА-00005',
     CURRENT_DATE - 600, CURRENT_DATE - 590, CURRENT_DATE - 580,
     (CURRENT_DATE + 120) - INTERVAL '6 months', 6, 15000, 4100, CURRENT_DATE + 120, 2, CURRENT_DATE - 5, 5, 15600.00, 'Кофейный автомат'),
(6,  'ТА-006 ТК «Лента»',        4, 2, 5, 3, 1, 'г. Санкт-Петербург, пр. Энгельса, д. 93', 'ТК «Лента», кассовая зона',    'UVR-2022-00058', 'ТА-00006',
     CURRENT_DATE - 1100, CURRENT_DATE - 1090, CURRENT_DATE - 1080,
     (CURRENT_DATE + 2) - INTERVAL '6 months', 6, 12000, 10600, CURRENT_DATE + 15, 2, CURRENT_DATE - 30, 5, 7450.00, 'Плановое ТО'),
(7,  'ТА-007 БЦ «Символ»',       2, 4, 6, 1, 2, 'г. Москва, ул. Нижегородская, д. 86',    'БЦ «Символ», 3 этаж',          'NCS-2023-00219', 'ТА-00007',
     CURRENT_DATE - 700, CURRENT_DATE - 690, CURRENT_DATE - 680,
     (CURRENT_DATE + 200) - INTERVAL '12 months', 12, 22000, 7300, CURRENT_DATE + 90, 1, CURRENT_DATE - 40, 3, 11200.00, NULL),
(8,  'ТА-008 Фитнес-клуб «Атлет»', 5, 7, NULL, 1, 3, 'г. Ярославль, ул. Свободы, д. 3',     'Фитнес-клуб, зона ресепшн',    'SLF-2022-00087', 'ТА-00008',
     CURRENT_DATE - 1000, CURRENT_DATE - 990, CURRENT_DATE - 980,
     (CURRENT_DATE + 15) - INTERVAL '6 months', 6, 16000, 8200, CURRENT_DATE + 30, 3, CURRENT_DATE - 18, 8, 5400.00, NULL),
(9,  'ТА-009 Автосалон «Восток»', 5, 8, 7, 2, 1, 'г. Ярославль, пр. Октября, д. 89',       'Автосалон, клиентская зона',   'BNC-2023-00334', 'ТА-00009',
     CURRENT_DATE - 650, CURRENT_DATE - 640, CURRENT_DATE - 630,
     (CURRENT_DATE - 10) - INTERVAL '6 months', 6, 14000, 13300, CURRENT_DATE + 10, 2, CURRENT_DATE - 25, 8, 900.00, 'Перегрев холодильного модуля'),
(10, 'ТА-010 ТЦ «Авиапарк»',     2, 1, NULL, 1, 2, 'г. Москва, ул. Ходынский б-р, д. 4',    'ТЦ «Авиапарк», 1 этаж',        'UVF-2024-00027', 'ТА-00010',
     CURRENT_DATE - 420, CURRENT_DATE - 410, CURRENT_DATE - 400,
     (CURRENT_DATE + 90) - INTERVAL '6 months', 6, 20000, 2600, CURRENT_DATE + 60, 2, CURRENT_DATE - 8, 3, 22300.00, 'Новый автомат'),
(11, 'ТА-011 Университет',       3, 3, 8, 3, 1, 'г. Москва, ул. Моховая, д. 11',          'Главный корпус, буфет',        'NCT-2021-00190', 'ТА-00011',
     CURRENT_DATE - 1400, CURRENT_DATE - 1380, CURRENT_DATE - 1370,
     (CURRENT_DATE - 3) - INTERVAL '6 months', 6, 30000, 27000, CURRENT_DATE + 7, 3, CURRENT_DATE - 50, 4, 3900.00, 'Замена платы управления'),
(12, 'ТА-012 Коворкинг «Пилот»', 4, 6, NULL, 1, 3, 'г. Санкт-Петербург, ул. Марата, д. 12', 'Коворкинг, кухня',             'JFM-2024-00041', 'ТА-00012',
     CURRENT_DATE - 300, CURRENT_DATE - 290, CURRENT_DATE - 280,
     (CURRENT_DATE + 150) - INTERVAL '12 months', 12, 18000, 1500, CURRENT_DATE - 2, 2, CURRENT_DATE - 3, 5, 8750.00, NULL);
SELECT setval('vending_machine_machine_id_seq', (SELECT max(machine_id) FROM vending_machine));

INSERT INTO equipment_type (name) VALUES
    ('Купюроприёмник'), ('Монетоприёмник'), ('Терминал оплаты'), ('Кофемашина'),
    ('Холодильный модуль'), ('Сенсорный экран'), ('Привод выдачи'), ('Модем');

INSERT INTO machine_equipment (machine_id, equipment_type_id, serial_number, is_ok) VALUES
    (1, 1, 'BV-1001', true), (1, 2, 'CN-2001', true), (1, 3, 'PX-3001', true), (1, 7, 'DR-4001', true), (1, 8, '861234050000001', true),
    (2, 1, 'BV-1002', true), (2, 2, 'CN-2002', true), (2, 3, 'PX-3002', true), (2, 6, 'TS-5002', true), (2, 8, '861234050000002', true),
    (3, 3, 'PX-3003', true), (3, 4, 'CF-6003', true), (3, 5, 'RF-7003', true), (3, 8, '861234050000003', true),
    (4, 1, 'BV-1004', false), (4, 2, 'CN-2004', true), (4, 7, 'DR-4004', false),
    (5, 1, 'BV-1005', true), (5, 2, 'CN-2005', true), (5, 4, 'CF-6005', true), (5, 5, 'RF-7005', true), (5, 8, '861234050000004', true),
    (6, 1, 'BV-1006', true), (6, 2, 'CN-2006', true), (6, 7, 'DR-4006', true), (6, 8, '861234050000005', true),
    (7, 3, 'PX-3007', true), (7, 6, 'TS-5007', true), (7, 7, 'DR-4007', true), (7, 8, '861234050000006', true),
    (8, 1, 'BV-1008', true), (8, 2, 'CN-2008', true), (8, 5, 'RF-7008', true),
    (9, 3, 'PX-3009', true), (9, 5, 'RF-7009', false), (9, 6, 'TS-5009', true), (9, 8, '861234050000007', true),
    (10, 1, 'BV-1010', true), (10, 2, 'CN-2010', true), (10, 3, 'PX-3010', true), (10, 7, 'DR-4010', true),
    (11, 1, 'BV-1011', true), (11, 2, 'CN-2011', true), (11, 6, 'TS-5011', false), (11, 8, '861234050000008', true),
    (12, 1, 'BV-1012', true), (12, 2, 'CN-2012', true), (12, 3, 'PX-3012', true), (12, 5, 'RF-7012', true);

INSERT INTO product (product_id, name, description, price, category) VALUES
    (1,  'Кола 0,33 л',        'Газированный напиток, банка 0,33 л',           90.00,  'Напитки'),
    (2,  'Вода 0,5 л',         'Негазированная вода в пластиковой бутылке',    60.00,  'Напитки'),
    (3,  'Энергетик 0,45 л',   'Энергетический напиток',                       130.00, 'Напитки'),
    (4,  'Сникерс 50 г',       'Батончик с арахисом и карамелью',              85.00,  'Снеки'),
    (5,  'Чипсы 40 г',         'Картофельные чипсы со вкусом сметаны',         110.00, 'Снеки'),
    (6,  'Шоколад 90 г',        'Молочный шоколад с фундуком',                  120.00, 'Снеки'),
    (7,  'Орешки 50 г',        'Жареный арахис',                               75.00,  'Снеки'),
    (8,  'Сэндвич с курицей',  'Сэндвич в упаковке, срок годности 5 суток',    190.00, 'Еда'),
    (9,  'Круассан',           'Слоёная выпечка с маслом',                     140.00, 'Еда'),
    (10, 'Американо',          'Чёрный кофе, 250 мл',                          120.00, 'Кофе'),
    (11, 'Капучино',           'Кофе с молочной пеной, 250 мл',                160.00, 'Кофе'),
    (12, 'Чай чёрный',         'Чёрный чай, 250 мл',                            80.00, 'Кофе');
SELECT setval('product_product_id_seq', (SELECT max(product_id) FROM product));

INSERT INTO payment_method (code, name) VALUES ('cash', 'Наличные'), ('card', 'Карта'), ('qr', 'QR');

-- Запасы товаров в аппаратах
INSERT INTO machine_inventory (machine_id, product_id, slot_code, quantity, min_quantity)
SELECT m.machine_id, p.product_id,
       'A' || lpad(((row_number() OVER (PARTITION BY m.machine_id)) )::text, 2, '0'),
       CASE
           WHEN m.machine_id = 4 THEN 1 + (p.product_id % 3)
           WHEN m.machine_id = 6 THEN 3 + (p.product_id % 6)
           WHEN m.machine_id = 9 THEN 2 + (p.product_id % 4)
           ELSE 12 + ((m.machine_id * 7 + p.product_id * 3) % 25)
       END,
       5
FROM vending_machine m
CROSS JOIN product p
WHERE NOT m.is_deleted
  AND (
      (m.model_id IN (1, 2, 6, 7) AND p.product_id BETWEEN 1 AND 9)       -- снековые
   OR (m.model_id IN (3, 4, 8)    AND p.product_id BETWEEN 1 AND 7)       -- снековые малые
   OR (m.model_id IN (5, 9)       AND p.product_id BETWEEN 10 AND 12)     -- кофейные
   OR (m.model_id = 5 AND p.product_id IN (1, 4))
  );

-- Продажи за последние 30 дней (генерация псевдослучайных данных)
SELECT setseed(0.2026);

DO $$
DECLARE
    r        record;
    v_prod   record;
    v_day    int;
    v_i      int;
    v_cnt    int;
    v_qty    int;
    v_hour   int;
    v_ts     timestamptz;
    v_pm     int;
    v_rnd    float8;
BEGIN
    FOR r IN
        SELECT m.machine_id, mt.supports_cash, mt.supports_card
        FROM vending_machine m
        JOIN machine_model md ON md.model_id = m.model_id
        JOIN machine_type mt ON mt.machine_type_id = md.machine_type_id
        WHERE NOT m.is_deleted AND m.status_id <> 2
    LOOP
        FOR v_day IN 0..29 LOOP
            v_cnt := round((5 + (r.machine_id % 5) * 2) * (0.6 + random() * 0.9))::int;
            IF extract(isodow FROM CURRENT_DATE - v_day) IN (6, 7) THEN
                v_cnt := round(v_cnt * 0.7)::int;
            END IF;
            FOR v_i IN 1..v_cnt LOOP
                SELECT i.product_id, p.price INTO v_prod
                FROM machine_inventory i
                JOIN product p ON p.product_id = i.product_id
                WHERE i.machine_id = r.machine_id
                ORDER BY random()
                LIMIT 1;

                v_qty := CASE WHEN random() < 0.86 THEN 1 ELSE 2 END;

                -- Пиковые часы: 8-10, 12-14, 17-19
                IF random() < 0.5 THEN
                    v_hour := (ARRAY[8, 9, 10, 12, 13, 14, 17, 18, 19])[1 + floor(random() * 9)::int];
                ELSE
                    v_hour := 6 + floor(random() * 17)::int;
                END IF;

                v_ts := ((CURRENT_DATE - v_day)::timestamp
                         + make_interval(hours => v_hour, mins => floor(random() * 60)::int))::timestamptz;

                v_rnd := random();
                IF r.supports_cash AND r.supports_card THEN
                    v_pm := CASE WHEN v_rnd < 0.45 THEN 1 WHEN v_rnd < 0.88 THEN 2 ELSE 3 END;
                ELSIF r.supports_cash THEN
                    v_pm := CASE WHEN v_rnd < 0.85 THEN 1 ELSE 3 END;
                ELSE
                    v_pm := CASE WHEN v_rnd < 0.8 THEN 2 ELSE 3 END;
                END IF;

                INSERT INTO sale (machine_id, product_id, quantity, unit_price, amount, sale_at, payment_method_id)
                VALUES (r.machine_id, v_prod.product_id, v_qty, v_prod.price, v_prod.price * v_qty, v_ts, v_pm);
            END LOOP;
        END LOOP;
    END LOOP;
END;
$$;

-- Обслуживание
INSERT INTO service_record (machine_id, service_date, work_description, problems, performer_id) VALUES
    (1,  CURRENT_DATE - 20, 'Плановая поверка, чистка купюроприёмника, пополнение товара', NULL, 3),
    (1,  CURRENT_DATE - 75, 'Замена привода выдачи A3', 'Износ привода', 3),
    (2,  CURRENT_DATE - 35, 'Плановое ТО, замена фильтров', NULL, 3),
    (3,  CURRENT_DATE - 12, 'Пополнение ингредиентов, промывка кофемашины', 'Низкий уровень молока', 4),
    (4,  CURRENT_DATE - 60, 'Диагностика: замятие товара', 'Неисправен привод выдачи', 5),
    (5,  CURRENT_DATE - 5,  'Пополнение кофе, чистка капучинатора', NULL, 5),
    (6,  CURRENT_DATE - 30, 'Плановое ТО', 'Требуется замена ремня', 5),
    (7,  CURRENT_DATE - 40, 'Обновление ПО терминала оплаты', NULL, 4),
    (8,  CURRENT_DATE - 18, 'Пополнение товара, инкассация', NULL, 8),
    (9,  CURRENT_DATE - 25, 'Осмотр холодильного модуля', 'Перегрев, требуется ремонт', 8),
    (10, CURRENT_DATE - 8,  'Ввод в эксплуатацию, первичная настройка', NULL, 3),
    (11, CURRENT_DATE - 50, 'Замена платы управления', 'Сбой платы управления', 4),
    (12, CURRENT_DATE - 3,  'Пополнение товара', NULL, 5);

-- События
INSERT INTO machine_event (machine_id, level, code, message, created_at, is_resolved) VALUES
    (4,  'critical', 'JAM',        'Замятие товара в ячейке A4',                       now() - INTERVAL '3 hours', false),
    (4,  'critical', 'NO_CHANGE',  'Нет сдачи: закончились монеты 10 руб.',             now() - INTERVAL '2 hours 40 minutes', false),
    (9,  'critical', 'OVERHEAT',   'Перегрев холодильного модуля (t = +14 °C)',         now() - INTERVAL '5 hours', false),
    (9,  'warning',  'LOW_STOCK',  'Заканчивается товар A2 (осталось 2 шт.)',          now() - INTERVAL '1 hour', false),
    (6,  'warning',  'SERVICE',    'Необходимо плановое ТО (до ' || to_char(CURRENT_DATE + 2, 'DD.MM.YYYY') || ')', now() - INTERVAL '6 hours', false),
    (1,  'warning',  'LOW_STOCK',  'Заканчивается товар A5 (осталось 3 шт.)',          now() - INTERVAL '40 minutes', false),
    (11, 'info',     'PAYMENT_OK', 'Успешная оплата: Товар выдан',                     now() - INTERVAL '12 minutes', true),
    (2,  'info',     'SALE',       'Успешная продажа: Капучино',                       now() - INTERVAL '9 minutes', true),
    (5,  'info',     'SALE',       'Успешная продажа: Американо',                      now() - INTERVAL '4 minutes', true),
    (3,  'warning',  'LOW_STOCK',  'Заканчивается молоко (осталось 15 %)',             now() - INTERVAL '20 minutes', false),
    (7,  'info',     'SYNC',       'Синхронизация телеметрии выполнена',               now() - INTERVAL '30 minutes', true),
    (12, 'info',     'SALE',       'Успешная продажа: Сникерс 50 г',                   now() - INTERVAL '2 minutes', true);

-- Инкассация
INSERT INTO cash_collection (machine_id, amount, collected_at, user_id, note) VALUES
    (1, 12000.00, now() - INTERVAL '20 days', 3, 'Плановая инкассация'),
    (1, 14500.00, now() - INTERVAL '7 days',  3, NULL),
    (2, 9800.00,  now() - INTERVAL '15 days', 3, NULL),
    (3, 7600.00,  now() - INTERVAL '12 days', 4, NULL),
    (5, 11200.00, now() - INTERVAL '5 days',  5, NULL),
    (7, 8400.00,  now() - INTERVAL '10 days', 4, NULL),
    (8, 4900.00,  now() - INTERVAL '18 days', 8, NULL),
    (10, 5000.00, now() - INTERVAL '8 days',  3, 'Первая инкассация'),
    (12, 3200.00, now() - INTERVAL '3 days',  5, NULL);

-- ТМЦ
INSERT INTO tmc_category (name) VALUES ('Запасные части'), ('Расходные материалы'), ('Ингредиенты'), ('Инструмент');

INSERT INTO tmc_item (item_id, category_id, name, unit, quantity, min_quantity, price) VALUES
    (1, 1, 'Привод выдачи (мотор-редуктор)', 'шт.',  6,  2, 3200.00),
    (2, 1, 'Плата управления',                'шт.',  3,  2, 14500.00),
    (3, 1, 'Купюроприёмник',                 'шт.',  2,  1, 21000.00),
    (4, 1, 'Монетоприёмник',                 'шт.',  4,  2, 9800.00),
    (5, 2, 'Фильтр кофемашины',              'шт.',  18, 5, 450.00),
    (6, 2, 'Ремень привода',                 'шт.',  9,  3, 780.00),
    (7, 2, 'Чистящее средство',              'л',    12, 4, 350.00),
    (8, 3, 'Кофе в зёрнах',                  'кг',   85, 20, 1250.00),
    (9, 3, 'Молоко сухое',                   'кг',   14, 10, 890.00),
    (10, 3, 'Сахар',                         'кг',   40, 10, 120.00),
    (11, 3, 'Стаканы 250 мл',                'шт.',  3500, 1000, 1.80),
    (12, 4, 'Набор отвёрток',                'компл.', 5, 2, 2400.00);
SELECT setval('tmc_item_item_id_seq', (SELECT max(item_id) FROM tmc_item));

INSERT INTO tmc_movement (item_id, machine_id, movement_type, quantity, moved_at, user_id, comment) VALUES
    (1, 4, 'out', 1, now() - INTERVAL '60 days', 5, 'Замена привода выдачи'),
    (5, 5, 'out', 2, now() - INTERVAL '5 days',  5, 'Плановое ТО'),
    (8, 5, 'out', 6, now() - INTERVAL '5 days',  5, 'Пополнение кофе'),
    (9, 3, 'out', 3, now() - INTERVAL '12 days', 4, 'Пополнение молока'),
    (11, 5, 'out', 300, now() - INTERVAL '5 days', 5, 'Пополнение стаканов'),
    (2, 11, 'out', 1, now() - INTERVAL '50 days', 4, 'Замена платы управления'),
    (6, 6, 'out', 1, now() - INTERVAL '30 days', 5, 'Замена ремня'),
    (8, NULL, 'in', 50, now() - INTERVAL '25 days', 2, 'Поставка от поставщика'),
    (11, NULL, 'in', 2000, now() - INTERVAL '25 days', 2, 'Поставка от поставщика'),
    (1, NULL, 'in', 5, now() - INTERVAL '20 days', 2, 'Поставка от поставщика'),
    (7, NULL, 'writeoff', 2, now() - INTERVAL '10 days', 2, 'Истёк срок годности');

-- Новости
INSERT INTO news (title, body, published_at, author_id) VALUES
    ('Обновление тарифов связи для модемов',
     'С 1 числа следующего месяца меняются тарифы корпоративной связи. Просьба проверить настройки APN на модемах SIM800C.',
     now() - INTERVAL '2 days', 1),
    ('Новые модели в каталоге',
     'В каталог добавлены кофейные автоматы ВендТех КФ-300. Инженерам, обслуживающим эти модели, необходимо пройти обучение.',
     now() - INTERVAL '5 days', 1),
    ('Плановое обслуживание сети',
     'В этом месяце плановое ТО ожидается у 5 аппаратов. График работ сформирован автоматически и доступен в веб-модуле.',
     now() - INTERVAL '9 days', 1),
    ('Итоги месяца: рост продаж кофе',
     'Продажи кофейных автоматов выросли на 12 %. Рекомендуем увеличить минимальный запас ингредиентов.',
     now() - INTERVAL '14 days', 1);

-- Заявки на обслуживание (график работ)
INSERT INTO work_order_type (code, name) VALUES
    ('planned',   'Плановое техническое обслуживание'),
    ('emergency', 'Аварийное обслуживание'),
    ('monitoring','Мониторинг');

INSERT INTO work_order_status (code, name) VALUES
    ('new',         'Новая'),
    ('in_progress', 'В работе'),
    ('closed',      'Закрыта'),
    ('cancelled',   'Отменена');

INSERT INTO work_order (work_order_id, number, machine_id, type_id, status_id, priority, scheduled_date, start_hour, duration_hours, travel_hours, engineer_id, description) VALUES
    (1, 'ЗН-00001', 1,  1, 1, 3, CURRENT_DATE,      9,  2, 2, NULL, 'Плановое ТО: поверка и пополнение'),
    (2, 'ЗН-00002', 6,  1, 1, 2, CURRENT_DATE,      11, 2, 2, NULL, 'Плановое ТО по межповерочному интервалу'),
    (3, 'ЗН-00003', 9,  2, 1, 1, CURRENT_DATE,      14, 2, 2, NULL, 'Авария: перегрев холодильного модуля'),
    (4, 'ЗН-00004', 4,  2, 1, 1, CURRENT_DATE,      10, 4, 2, NULL, 'Авария: замятие товара, нет сдачи'),
    (5, 'ЗН-00005', 2,  1, 1, 3, CURRENT_DATE + 1,  9,  3, 2, NULL, 'Плановое ТО'),
    (6, 'ЗН-00006', 11, 1, 1, 2, CURRENT_DATE + 1,  13, 3, 2, NULL, 'Плановое ТО после замены платы'),
    (7, 'ЗН-00007', 3,  3, 1, 4, CURRENT_DATE + 2,  10, 2, 2, NULL, 'Мониторинг: низкий уровень молока'),
    (8, 'ЗН-00008', 8,  1, 1, 3, CURRENT_DATE + 2,  14, 3, 2, NULL, 'Плановое ТО'),
    (9, 'ЗН-00009', 12, 3, 2, 4, CURRENT_DATE - 1,  10, 2, 2, 5,    'Мониторинг: пополнение товара'),
    (10,'ЗН-00010', 5,  1, 3, 3, CURRENT_DATE - 5,  9,  2, 2, 5,    'Плановое ТО выполнено'),
    (11,'ЗН-00011', 10, 1, 2, 3, CURRENT_DATE,      15, 2, 2, 3,    'Плановое ТО'),
    (12,'ЗН-00012', 7,  3, 4, 5, CURRENT_DATE - 2,  12, 1, 2, NULL, 'Отменена: перенос по просьбе франчайзи');
SELECT setval('work_order_work_order_id_seq', (SELECT max(work_order_id) FROM work_order));

INSERT INTO work_order_status_history (work_order_id, old_status_id, new_status_id, changed_at, changed_by, comment) VALUES
    (1, NULL, 1, now() - INTERVAL '1 day', 1, 'Создана автоматически'),
    (9, NULL, 1, now() - INTERVAL '2 days', 1, 'Создана автоматически'),
    (9, 1, 2, now() - INTERVAL '1 day', 5, 'Принята в работу'),
    (10, NULL, 1, now() - INTERVAL '6 days', 1, 'Создана автоматически'),
    (10, 1, 2, now() - INTERVAL '5 days', 5, 'Принята в работу'),
    (10, 2, 3, now() - INTERVAL '5 days' + INTERVAL '3 hours', 5, 'Протокол осмотра сохранён'),
    (11, NULL, 1, now() - INTERVAL '1 day', 1, 'Создана автоматически'),
    (11, 1, 2, now() - INTERVAL '3 hours', 3, 'Принята инженером'),
    (12, NULL, 1, now() - INTERVAL '3 days', 1, 'Создана автоматически'),
    (12, 1, 4, now() - INTERVAL '2 days', 1, 'Отменена пользователем');

INSERT INTO machine_status_history (machine_id, old_status_id, new_status_id, changed_at, changed_by, reason) VALUES
    (4, 1, 2, now() - INTERVAL '3 hours', 1, 'Замятие товара, нет связи'),
    (9, 1, 2, now() - INTERVAL '5 hours', 1, 'Перегрев холодильного модуля'),
    (6, 1, 3, now() - INTERVAL '1 day', 1, 'Плановое ТО'),
    (11, 2, 3, now() - INTERVAL '50 days', 4, 'Замена платы управления'),
    (11, 3, 3, now() - INTERVAL '1 day', 1, 'Плановое ТО');

INSERT INTO notification (machine_id, user_id, level, title, message, source, created_at) VALUES
    (4, 1, 'critical', 'Ошибка: Нет сдачи', 'Используйте точную сумму.', 'server', now() - INTERVAL '2 hours 40 minutes'),
    (4, 1, 'critical', 'Ошибка: Замятие товара', 'ТА-004 Вокзал «Химки»: замятие в ячейке A4.', 'server', now() - INTERVAL '3 hours'),
    (9, 1, 'critical', 'Ошибка: Перегрев', 'ТА-009 Автосалон «Восток»: перегрев холодильного модуля.', 'server', now() - INTERVAL '5 hours'),
    (9, 1, 'warning',  'Внимание: Заканчивается товар', 'Товар A2 (осталось 2 шт.)', 'server', now() - INTERVAL '1 hour'),
    (1, 1, 'warning',  'Внимание: Заканчивается товар', 'Товар A5 (осталось 3 шт.)', 'server', now() - INTERVAL '40 minutes'),
    (11, 1, 'info',    'Успешно: Товар выдан', 'Спасибо за покупку!', 'server', now() - INTERVAL '12 minutes');

ANALYZE;

COMMIT;

-- =====================================================================================
-- 12. ПРОВЕРКА (результат выполнения запроса можно увидеть во вкладке «Сообщения»)
-- =====================================================================================
SELECT 'Торговых автоматов' AS object, count(*) AS cnt FROM vending_machine WHERE NOT is_deleted
UNION ALL SELECT 'Компаний', count(*) FROM company
UNION ALL SELECT 'Пользователей', count(*) FROM app_user
UNION ALL SELECT 'Товаров', count(*) FROM product
UNION ALL SELECT 'Продаж', count(*) FROM sale
UNION ALL SELECT 'Записей об обслуживании', count(*) FROM service_record
UNION ALL SELECT 'Заявок на обслуживание', count(*) FROM work_order
UNION ALL SELECT 'Событий', count(*) FROM machine_event;
