"""Les marques de test des outils."""


def pytest_configure(config):
    config.addinivalue_line(
        "markers",
        "longue: une preuve trop lente pour la CI d'une PR, jouée la nuit",
    )
    config.addinivalue_line(
        "markers",
        "chronometre: une mesure de durée, que la CI ne joue pas",
    )
