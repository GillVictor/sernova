/// `TypeValeur` of a category characteristic.
enum AttributeValueType {
  text,
  number,
  boolean,
  list,
  unknown;

  static AttributeValueType parse(Object? v) => switch (v) {
        'Texte' => AttributeValueType.text,
        'Nombre' => AttributeValueType.number,
        'Booleen' => AttributeValueType.boolean,
        'Liste' => AttributeValueType.list,
        _ => AttributeValueType.unknown,
      };
}

/// EP-022 item. Assumed fields (OP-50), as the administration web reads them:
/// `{id, name, valueType, required, options}` with `options` a comma separated
/// text (D34).
class AttributeDefinition {
  const AttributeDefinition({
    required this.id,
    required this.name,
    required this.valueType,
    this.required = false,
    this.options = const [],
  });

  final String id;
  final String name;
  final AttributeValueType valueType;
  final bool required;
  final List<String> options;

  factory AttributeDefinition.fromJson(Map<String, dynamic> j) => AttributeDefinition(
        id: j['id'] as String,
        name: (j['name'] as String?) ?? '',
        valueType: AttributeValueType.parse(j['valueType']),
        required: j['required'] == true,
        options: [
          for (final o in ((j['options'] as String?) ?? '').split(','))
            if (o.trim().isNotEmpty) o.trim(),
        ],
      );
}
