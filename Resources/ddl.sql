create table LongRunningTask
(
    Id        TEXT
        constraint LongRunningTask_pk
            primary key,
    TaskType  TEXT    not null,
    State     integer not null,
    CreatedAt TEXT    not null,
    UpdatedAt TEXT,
    Details   TEXT
);

create index LongRunningTask_State_Date
    on LongRunningTask (State, CreatedAt);

create table Product
(
    Id       INTEGER
        primary key autoincrement,
    Name     TEXT not null,
    Brand    TEXT,
    Category TEXT
);

create table SellerProduct
(
    Id              INTEGER
        primary key autoincrement,
    SellerName      TEXT    not null,
    ProductId       INTEGER not null
        constraint FK_Product_Id
            references Product,
    SellerProductId TEXT    not null
);

