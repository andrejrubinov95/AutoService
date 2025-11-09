-- порядок важен из-за FK
DELETE FROM doc.poitem WHERE notes = 'autotest' OR poid IN (SELECT poid FROM doc.purchaseorder WHERE notes LIKE 'autotest%');
DELETE FROM doc.purchaseorder WHERE notes LIKE 'autotest%';

DELETE FROM doc.workorder WHERE notes LIKE 'autotest%';

-- можно добавить чистку прочих тестовых сущностей по меткам
